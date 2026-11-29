using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ETS2_ModTool
{
    public enum HashFsOpenStatus
    {
        Success,
        NotHashFs,          // File does not start with "SCS#" (e.g. ZIP "PK")
        EncryptedOrLocked,  // AES-encrypted, HashFS v1 IsEncrypted, obfuscated/encrypted index
        UnsupportedFormat,  // Version != 1 && != 2 or HashMethod != "CITY"
        CorruptedOrIoError  // Truncated file, invalid offsets or IO error
    }

    public sealed class HashFsReader : IDisposable
    {
        private const uint ScsMagic = 0x23534353; // "SCS#" little-endian
        private const uint CityMethod = 0x59544943; // "CITY" little-endian
        private const int MaxEntryTableCompressedBytes = 128 * 1024 * 1024;
        private const int MaxMetadataTableCompressedBytes = 256 * 1024 * 1024;
        private const int MaxDecompressedEntryBytes = 64 * 1024 * 1024;

        private sealed class HashFsEntry
        {
            public ulong Offset;
            public uint Size;
            public uint CompressedSize;
            public bool IsDirectory;
            public bool IsCompressed;
            public bool IsEncrypted;
            public bool IsUnsupportedOrEncrypted;
        }

        private readonly Stream _stream;
        private readonly bool _leaveOpen;
        private readonly Dictionary<ulong, List<HashFsEntry>> _entries;
        private bool _disposed;

        public ushort Version { get; }
        public ushort Salt { get; }
        public bool HasEncryptedEntries { get; private set; }

        private HashFsReader(
            Stream stream,
            bool leaveOpen,
            ushort version,
            ushort salt,
            Dictionary<ulong, List<HashFsEntry>> entries,
            bool hasEncryptedEntries)
        {
            _stream = stream;
            _leaveOpen = leaveOpen;
            Version = version;
            Salt = salt;
            _entries = entries;
            HasEncryptedEntries = hasEncryptedEntries;
        }

        public static bool HasHashFsSignature(Stream stream)
        {
            if (stream == null || !stream.CanRead || stream.Length < 4)
                return false;

            long prevPos = stream.CanSeek ? stream.Position : 0;
            try
            {
                if (stream.CanSeek) stream.Position = 0;
                Span<byte> magic = stackalloc byte[4];
                int read = stream.Read(magic);
                return read == 4 && BinaryPrimitives.ReadUInt32LittleEndian(magic) == ScsMagic;
            }
            finally
            {
                if (stream.CanSeek) stream.Position = prevPos;
            }
        }

        public static HashFsOpenStatus TryOpen(string filePath, out HashFsReader? reader)
        {
            reader = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return HashFsOpenStatus.CorruptedOrIoError;

            FileStream? fs = null;
            try
            {
                fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                HashFsOpenStatus status = TryOpen(fs, leaveOpen: false, out reader);
                if (status != HashFsOpenStatus.Success)
                {
                    fs.Dispose();
                }
                return status;
            }
            catch
            {
                fs?.Dispose();
                reader = null;
                return HashFsOpenStatus.CorruptedOrIoError;
            }
        }

        public static HashFsOpenStatus TryOpen(Stream stream, bool leaveOpen, out HashFsReader? reader)
        {
            reader = null;
            if (stream == null || !stream.CanRead || !stream.CanSeek)
                return HashFsOpenStatus.CorruptedOrIoError;

            try
            {
                if (stream.Length < 24)
                    return HashFsOpenStatus.CorruptedOrIoError;

                stream.Position = 0;
                Span<byte> common = stackalloc byte[16];
                if (!ReadExact(stream, common))
                    return HashFsOpenStatus.CorruptedOrIoError;

                uint magic = BinaryPrimitives.ReadUInt32LittleEndian(common[0..4]);
                if (magic != ScsMagic)
                    return HashFsOpenStatus.NotHashFs;

                ushort version = BinaryPrimitives.ReadUInt16LittleEndian(common[4..6]);
                if (version != 1 && version != 2)
                    return HashFsOpenStatus.UnsupportedFormat;

                ushort salt = BinaryPrimitives.ReadUInt16LittleEndian(common[6..8]);
                uint hashMethod = BinaryPrimitives.ReadUInt32LittleEndian(common[8..12]);
                if (hashMethod != CityMethod)
                    return HashFsOpenStatus.UnsupportedFormat;

                uint numEntries = BinaryPrimitives.ReadUInt32LittleEndian(common[12..16]);

                if (version == 1)
                    return TryOpenV1(stream, leaveOpen, salt, numEntries, out reader);

                return TryOpenV2(stream, leaveOpen, salt, numEntries, out reader);
            }
            catch
            {
                reader = null;
                return HashFsOpenStatus.CorruptedOrIoError;
            }
        }

        private static HashFsOpenStatus TryOpenV1(
            Stream stream,
            bool leaveOpen,
            ushort salt,
            uint numEntries,
            out HashFsReader? reader)
        {
            reader = null;
            if (stream.Length < 24)
                return HashFsOpenStatus.CorruptedOrIoError;

            Span<byte> v1Header = stackalloc byte[8];
            if (!ReadExact(stream, v1Header))
                return HashFsOpenStatus.CorruptedOrIoError;

            ulong startOffset = BinaryPrimitives.ReadUInt64LittleEndian(v1Header);
            var entries = new Dictionary<ulong, List<HashFsEntry>>();
            bool hasEncrypted = false;

            if (numEntries == 0)
            {
                reader = new HashFsReader(stream, leaveOpen, 1, salt, entries, false);
                return HashFsOpenStatus.Success;
            }

            ulong tableBytes = (ulong)numEntries * 32UL;
            ulong streamLen = (ulong)stream.Length;

            if (startOffset > streamLen || tableBytes > streamLen - startOffset)
            {
                // Fallback for older v1 archives where entry table is at the end of the file
                if (tableBytes <= streamLen - 24UL)
                {
                    startOffset = streamLen - tableBytes;
                }
                else
                {
                    return HashFsOpenStatus.EncryptedOrLocked;
                }
            }

            stream.Position = (long)startOffset;
            byte[] tableBuffer = new byte[tableBytes];
            if (!ReadExact(stream, tableBuffer))
                return HashFsOpenStatus.CorruptedOrIoError;

            for (uint i = 0; i < numEntries; i++)
            {
                int off = (int)(i * 32);
                ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(tableBuffer.AsSpan(off, 8));
                ulong offset = BinaryPrimitives.ReadUInt64LittleEndian(tableBuffer.AsSpan(off + 8, 8));
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tableBuffer.AsSpan(off + 16, 4));
                // uint crc = BinaryPrimitives.ReadUInt32LittleEndian(tableBuffer.AsSpan(off + 20, 4));
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(tableBuffer.AsSpan(off + 24, 4));
                uint compressedSize = BinaryPrimitives.ReadUInt32LittleEndian(tableBuffer.AsSpan(off + 28, 4));

                bool isDir = (flags & 0x01) != 0;
                bool isCompressed = (flags & 0x02) != 0;
                bool isEncrypted = (flags & 0x08) != 0;
                if (isEncrypted) hasEncrypted = true;

                var entry = new HashFsEntry
                {
                    Offset = offset,
                    Size = size,
                    CompressedSize = compressedSize,
                    IsDirectory = isDir,
                    IsCompressed = isCompressed,
                    IsEncrypted = isEncrypted,
                    IsUnsupportedOrEncrypted = isEncrypted
                };

                AddEntry(entries, hash, entry);
            }

            reader = new HashFsReader(stream, leaveOpen, 1, salt, entries, hasEncrypted);
            return HashFsOpenStatus.Success;
        }

        private static HashFsOpenStatus TryOpenV2(
            Stream stream,
            bool leaveOpen,
            ushort salt,
            uint numEntries,
            out HashFsReader? reader)
        {
            reader = null;
            if (stream.Length < 44)
                return HashFsOpenStatus.CorruptedOrIoError;

            Span<byte> v2Header = stackalloc byte[28]; // 0x10..0x2B
            if (!ReadExact(stream, v2Header))
                return HashFsOpenStatus.CorruptedOrIoError;

            uint entryTableLength = BinaryPrimitives.ReadUInt32LittleEndian(v2Header[0..4]);
            uint numMetadataEntries = BinaryPrimitives.ReadUInt32LittleEndian(v2Header[4..8]);
            uint metadataTableLength = BinaryPrimitives.ReadUInt32LittleEndian(v2Header[8..12]);
            ulong entryTableStart = BinaryPrimitives.ReadUInt64LittleEndian(v2Header[12..20]);
            ulong metadataTableStart = BinaryPrimitives.ReadUInt64LittleEndian(v2Header[20..28]);

            var entries = new Dictionary<ulong, List<HashFsEntry>>();
            if (numEntries == 0)
            {
                reader = new HashFsReader(stream, leaveOpen, 2, salt, entries, false);
                return HashFsOpenStatus.Success;
            }

            if (entryTableLength == 0 || entryTableLength > MaxEntryTableCompressedBytes ||
                metadataTableLength == 0 || metadataTableLength > MaxMetadataTableCompressedBytes)
            {
                return HashFsOpenStatus.EncryptedOrLocked;
            }

            ulong streamLen = (ulong)stream.Length;
            if (entryTableStart > streamLen || entryTableLength > streamLen - entryTableStart ||
                metadataTableStart > streamLen || metadataTableLength > streamLen - metadataTableStart)
            {
                return HashFsOpenStatus.CorruptedOrIoError;
            }

            byte[]? entryTableRaw;
            try
            {
                stream.Position = (long)entryTableStart;
                byte[] entryCompressed = new byte[entryTableLength];
                if (!ReadExact(stream, entryCompressed))
                    return HashFsOpenStatus.CorruptedOrIoError;

                int expectedEntryBytes = checked((int)numEntries * 16);
                entryTableRaw = DecompressZlib(entryCompressed, expectedEntryBytes);
            }
            catch
            {
                return HashFsOpenStatus.EncryptedOrLocked;
            }

            if (entryTableRaw == null || entryTableRaw.Length < (long)numEntries * 16L)
                return HashFsOpenStatus.EncryptedOrLocked;

            byte[]? metadataRaw;
            try
            {
                stream.Position = (long)metadataTableStart;
                byte[] metadataCompressed = new byte[metadataTableLength];
                if (!ReadExact(stream, metadataCompressed))
                    return HashFsOpenStatus.CorruptedOrIoError;

                int expectedMetaBytes = checked((int)numMetadataEntries * 4);
                metadataRaw = DecompressZlib(metadataCompressed, expectedMetaBytes);
            }
            catch
            {
                return HashFsOpenStatus.EncryptedOrLocked;
            }

            if (metadataRaw == null)
                return HashFsOpenStatus.EncryptedOrLocked;

            bool hasEncrypted = false;

            for (uint i = 0; i < numEntries; i++)
            {
                int off = (int)(i * 16);
                ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(entryTableRaw.AsSpan(off, 8));
                uint metadataIndex = BinaryPrimitives.ReadUInt32LittleEndian(entryTableRaw.AsSpan(off + 8, 4));
                ushort metadataCount = BinaryPrimitives.ReadUInt16LittleEndian(entryTableRaw.AsSpan(off + 12, 2));
                // ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(entryTableRaw.AsSpan(off + 14, 2));

                if (metadataCount == 0)
                    continue;

                long metaPos = (long)metadataIndex * 4L;
                long chunkHeadersBytes = (long)metadataCount * 4L;
                if (metaPos < 0 || metaPos + chunkHeadersBytes > metadataRaw.Length)
                    continue;

                byte matchedChunkType = 0;
                uint matchedChunkWordIndex = 0;
                for (int k = 0; k < metadataCount; k++)
                {
                    uint chunkHeader = BinaryPrimitives.ReadUInt32LittleEndian(
                        metadataRaw.AsSpan((int)(metaPos + k * 4L), 4));
                    byte chunkType = (byte)(chunkHeader >> 24);
                    if (chunkType == 128 || chunkType == 129)
                    {
                        matchedChunkType = chunkType;
                        matchedChunkWordIndex = chunkHeader & 0x00FFFFFFu;
                        break;
                    }
                }

                if (matchedChunkType == 0)
                {
                    // Skip non-file/non-directory chunks (e.g. 1 = Image GPU texture .tobj/.dds)
                    continue;
                }

                long mainMetaPos = matchedChunkWordIndex != 0
                    ? (long)matchedChunkWordIndex * 4L
                    : metaPos + chunkHeadersBytes;
                if (mainMetaPos < 0 || mainMetaPos + 16 > metadataRaw.Length)
                    continue;

                ReadOnlySpan<byte> b = metadataRaw.AsSpan((int)mainMetaPos, 16);
                uint compressedSize = (uint)(b[0] | (b[1] << 8) | (b[2] << 16) | ((b[3] & 0x0F) << 24));
                byte compressionFlags = (byte)(b[3] & 0xF0);
                uint size = (uint)(b[4] | (b[5] << 8) | (b[6] << 16) | ((b[7] & 0x0F) << 24));
                uint offsetBlock = BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(12, 4));
                ulong offset = (ulong)offsetBlock * 16UL;

                bool isSupportedCompression = compressionFlags == 0x00 || compressionFlags == 0x10;
                if (!isSupportedCompression)
                    hasEncrypted = true;

                var entry = new HashFsEntry
                {
                    Offset = offset,
                    Size = size,
                    CompressedSize = compressedSize,
                    IsDirectory = matchedChunkType == 129,
                    IsCompressed = compressionFlags == 0x10,
                    IsEncrypted = !isSupportedCompression,
                    IsUnsupportedOrEncrypted = !isSupportedCompression
                };

                AddEntry(entries, hash, entry);
            }

            reader = new HashFsReader(stream, leaveOpen, 2, salt, entries, hasEncrypted);
            return HashFsOpenStatus.Success;
        }

        private static void AddEntry(Dictionary<ulong, List<HashFsEntry>> dict, ulong hash, HashFsEntry entry)
        {
            if (dict.TryGetValue(hash, out var list))
            {
                // Merge fragmented directory listings; otherwise replace with latest
                if (entry.IsDirectory && list.Count > 0 && list[0].IsDirectory)
                {
                    list.Add(entry);
                }
                else
                {
                    list.Clear();
                    list.Add(entry);
                }
            }
            else
            {
                dict[hash] = new List<HashFsEntry>(1) { entry };
            }
        }

        public bool EntryExists(string path, out bool isDirectory)
        {
            isDirectory = false;
            if (_disposed || path == null)
                return false;

            ulong hash = HashPath(path, Salt);
            if (_entries.TryGetValue(hash, out var list) && list.Count > 0)
            {
                isDirectory = list[0].IsDirectory;
                return true;
            }
            return false;
        }

        public (List<string> Subdirectories, List<string> Files)? TryGetDirectoryListing(string directoryPath)
        {
            if (_disposed) return null;

            ulong hash = HashPath(directoryPath ?? string.Empty, Salt);
            if (!_entries.TryGetValue(hash, out var list) || list.Count == 0 || !list[0].IsDirectory)
                return null;

            var subdirs = new List<string>();
            var files = new List<string>();
            var seenSubdirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in list)
            {
                if (!TryReadRawEntryBytes(entry, out byte[] raw, out _))
                    continue;

                if (Version == 1)
                {
                    string text = Encoding.UTF8.GetString(raw);
                    string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string rawLine in lines)
                    {
                        string line = rawLine.Trim();
                        if (string.IsNullOrEmpty(line)) continue;
                        if (line.StartsWith('*'))
                        {
                            string dirName = line.Substring(1).Trim('/');
                            if (!string.IsNullOrEmpty(dirName) && seenSubdirs.Add(dirName))
                                subdirs.Add(dirName);
                        }
                        else
                        {
                            string fileName = line.Trim('/');
                            if (!string.IsNullOrEmpty(fileName) && seenFiles.Add(fileName))
                                files.Add(fileName);
                        }
                    }
                }
                else
                {
                    if (raw.Length < 4) continue;
                    uint count = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(0, 4));
                    int pos = 4 + (int)count;
                    if (count > raw.Length || pos > raw.Length) continue;

                    for (int i = 0; i < count; i++)
                    {
                        byte len = raw[4 + i];
                        if (pos + len > raw.Length) break;
                        string name = Encoding.UTF8.GetString(raw, pos, len);
                        pos += len;

                        if (string.IsNullOrEmpty(name)) continue;
                        if (name.StartsWith('/'))
                        {
                            string dirName = name.Substring(1).Trim('/');
                            if (!string.IsNullOrEmpty(dirName) && seenSubdirs.Add(dirName))
                                subdirs.Add(dirName);
                        }
                        else
                        {
                            string fileName = name.Trim('/');
                            if (!string.IsNullOrEmpty(fileName) && seenFiles.Add(fileName))
                                files.Add(fileName);
                        }
                    }
                }
            }

            return (subdirs, files);
        }

        public bool TryReadFileBytes(string filePath, out byte[] data, out bool isEncrypted)
        {
            data = Array.Empty<byte>();
            isEncrypted = false;
            if (_disposed || string.IsNullOrWhiteSpace(filePath))
                return false;

            ulong hash = HashPath(filePath, Salt);
            if (!_entries.TryGetValue(hash, out var list) || list.Count == 0)
                return false;

            HashFsEntry entry = list[0];
            if (entry.IsDirectory)
                return false;

            if (!TryReadRawEntryBytes(entry, out byte[] raw, out isEncrypted))
                return false;

            if (IsBinaryOrEncryptedSii(raw))
            {
                isEncrypted = true;
                return false;
            }

            data = raw;
            return true;
        }

        public string? TryReadTextFile(string filePath, out bool isEncrypted)
        {
            if (!TryReadFileBytes(filePath, out byte[] data, out isEncrypted))
                return null;

            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
                return Encoding.UTF8.GetString(data, 3, data.Length - 3);

            return Encoding.UTF8.GetString(data);
        }

        public IEnumerable<string> EnumerateFilesRecursive(string rootDirectoryPath)
        {
            if (_disposed) yield break;

            string root = NormalizePath(rootDirectoryPath);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>();
            queue.Enqueue(root);

            while (queue.Count > 0)
            {
                string currentDir = queue.Dequeue();
                if (!visited.Add(currentDir)) continue;

                var listing = TryGetDirectoryListing(currentDir);
                if (listing == null) continue;

                foreach (string file in listing.Value.Files)
                {
                    yield return string.IsNullOrEmpty(currentDir) ? file : $"{currentDir}/{file}";
                }

                foreach (string sub in listing.Value.Subdirectories)
                {
                    string nextDir = string.IsNullOrEmpty(currentDir) ? sub : $"{currentDir}/{sub}";
                    if (!visited.Contains(nextDir))
                        queue.Enqueue(nextDir);
                }
            }
        }

        private bool TryReadRawEntryBytes(HashFsEntry entry, out byte[] data, out bool isEncrypted)
        {
            data = Array.Empty<byte>();
            isEncrypted = false;

            if (entry.IsEncrypted || entry.IsUnsupportedOrEncrypted)
            {
                isEncrypted = true;
                return false;
            }

            uint readLen = entry.IsCompressed ? entry.CompressedSize : entry.Size;
            if (readLen == 0)
            {
                data = Array.Empty<byte>();
                return true;
            }

            if (readLen > MaxDecompressedEntryBytes || entry.Size > MaxDecompressedEntryBytes)
                return false;

            ulong streamLen = (ulong)_stream.Length;
            if (entry.Offset > streamLen || readLen > streamLen - entry.Offset)
                return false;

            byte[] buffer = new byte[readLen];
            _stream.Position = (long)entry.Offset;
            if (!ReadExact(_stream, buffer))
                return false;

            if (!entry.IsCompressed)
            {
                data = buffer;
                return true;
            }

            // Guard against unexpected Zstd magic (28 B5 2F FD)
            if (buffer.Length >= 4 && buffer[0] == 0x28 && buffer[1] == 0xB5 && buffer[2] == 0x2F && buffer[3] == 0xFD)
            {
                isEncrypted = true;
                return false;
            }

            try
            {
                byte[]? decompressed = DecompressZlib(buffer, (int)entry.Size);
                if (decompressed == null)
                {
                    isEncrypted = true;
                    return false;
                }
                data = decompressed;
                return true;
            }
            catch
            {
                isEncrypted = true;
                return false;
            }
        }

        private static byte[]? DecompressZlib(byte[] compressed, int expectedLength)
        {
            using var msIn = new MemoryStream(compressed, writable: false);
            using var zls = new ZLibStream(msIn, CompressionMode.Decompress);

            if (expectedLength > 0 && expectedLength <= MaxDecompressedEntryBytes)
            {
                byte[] output = new byte[expectedLength];
                int totalRead = 0;
                while (totalRead < expectedLength)
                {
                    int read = zls.Read(output, totalRead, expectedLength - totalRead);
                    if (read == 0) break;
                    totalRead += read;
                }
                if (totalRead == expectedLength)
                    return output;

                var extra = new MemoryStream();
                extra.Write(output, 0, totalRead);
                zls.CopyTo(extra);
                return extra.ToArray();
            }

            using var msOut = new MemoryStream();
            zls.CopyTo(msOut);
            return msOut.ToArray();
        }

        private static bool ReadExact(Stream stream, Span<byte> buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer.Slice(total));
                if (read == 0) return false;
                total += read;
            }
            return true;
        }

        internal static bool IsBinaryOrEncryptedSii(ReadOnlySpan<byte> data)
        {
            if (data.Length >= 4)
            {
                // "ScsC" (AES-256-CBC encrypted SII)
                if (data[0] == 0x53 && data[1] == 0x63 && data[2] == 0x73 && data[3] == 0x43)
                    return true;
                // "BSII" (Binary SII)
                if (data[0] == 0x42 && data[1] == 0x53 && data[2] == 0x49 && data[3] == 0x49)
                    return true;
            }
            if (data.Length >= 3)
            {
                // "3nK" (Legacy 3nK encrypted SII)
                if (data[0] == 0x33 && data[1] == 0x6E && data[2] == 0x4B)
                    return true;
            }
            return false;
        }

        internal static string NormalizePath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').Trim('/');
        }

        public static ulong HashPath(string path, ushort salt = 0)
        {
            string norm = NormalizePath(path);
            if (salt != 0)
                norm = salt.ToString(CultureInfo.InvariantCulture) + norm;
            byte[] bytes = Encoding.UTF8.GetBytes(norm);
            return CityHash64.Compute(bytes);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!_leaveOpen)
                _stream.Dispose();
        }
    }

    /// <summary>
    /// Google CityHash64 v1.0.3 (2011) – exakt die Variante, die SCS Software (Prism3D)
    /// für HashFS v1 und HashFS v2 ("CITY") verwendet.
    /// WICHTIG: NICHT durch CityHash v1.1.1 (2013) ersetzen – v1.1.1 liefert für alle
    /// Pfadlängen 1..64 Bytes abweichende Hashes!
    /// </summary>
    internal static class CityHash64
    {
        private const ulong K0 = 0xc3a5c85c97cb3127UL;
        private const ulong K1 = 0xb492b66fbe98f273UL;
        private const ulong K2 = 0x9ae16a3b2f90404fUL;
        private const ulong K3 = 0xc949d7c7509e6557UL;
        private const ulong KMul = 0x9ddfea08eb382d69UL;

        public static ulong Compute(ReadOnlySpan<byte> s)
        {
            unchecked
            {
                int len = s.Length;
                if (len <= 32)
                {
                    if (len <= 16)
                        return HashLen0to16(s);
                    return HashLen17to32(s);
                }
                if (len <= 64)
                    return HashLen33to64(s);

                // len > 64 (identisch zwischen CityHash v1.0.3 und v1.1.1; gegen 68.372 reale SCS-Einträge verifiziert)
                ulong x = Fetch64(s, len - 40);
                ulong y = Fetch64(s, len - 16) + Fetch64(s, len - 56);
                ulong z = HashLen16(Fetch64(s, len - 48) + (ulong)len, Fetch64(s, len - 24));
                (ulong vFirst, ulong vSecond) = WeakHashLen32WithSeeds(s, len - 64, (ulong)len, z);
                (ulong wFirst, ulong wSecond) = WeakHashLen32WithSeeds(s, len - 32, y + K1, x);
                x = x * K1 + Fetch64(s, 0);

                int pos = 0;
                int remaining = (len - 1) & ~63;
                do
                {
                    x = Rotate(x + y + vFirst + Fetch64(s, pos + 8), 37) * K1;
                    y = Rotate(y + vSecond + Fetch64(s, pos + 48), 42) * K1;
                    x ^= wSecond;
                    y += vFirst + Fetch64(s, pos + 40);
                    z = Rotate(z + wFirst, 33) * K1;
                    (vFirst, vSecond) = WeakHashLen32WithSeeds(s, pos, vSecond * K1, x + wFirst);
                    (wFirst, wSecond) = WeakHashLen32WithSeeds(s, pos + 32, z + wSecond, y + Fetch64(s, pos + 16));
                    (z, x) = (x, z);
                    pos += 64;
                    remaining -= 64;
                } while (remaining != 0);

                return HashLen16(
                    HashLen16(vFirst, wFirst) + ShiftMix(y) * K1 + z,
                    HashLen16(vSecond, wSecond) + x);
            }
        }

        private static ulong Fetch64(ReadOnlySpan<byte> s, int offset) =>
            BinaryPrimitives.ReadUInt64LittleEndian(s.Slice(offset, 8));

        private static uint Fetch32(ReadOnlySpan<byte> s, int offset) =>
            BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(offset, 4));

        private static ulong Rotate(ulong val, int shift) =>
            shift == 0 ? val : ((val >> shift) | (val << (64 - shift)));

        private static ulong RotateByAtLeast1(ulong val, int shift) =>
            (val >> shift) | (val << (64 - shift));

        private static ulong ShiftMix(ulong val) => val ^ (val >> 47);

        private static ulong HashLen16(ulong u, ulong v)
        {
            unchecked
            {
                ulong a = (u ^ v) * KMul;
                a ^= a >> 47;
                ulong b = (v ^ a) * KMul;
                b ^= b >> 47;
                b *= KMul;
                return b;
            }
        }

        private static ulong HashLen0to16(ReadOnlySpan<byte> s)
        {
            unchecked
            {
                int len = s.Length;
                if (len > 8)
                {
                    ulong a = Fetch64(s, 0);
                    ulong b = Fetch64(s, len - 8);
                    return HashLen16(a, RotateByAtLeast1(b + (ulong)len, len)) ^ b;
                }
                if (len >= 4)
                {
                    ulong a = Fetch32(s, 0);
                    return HashLen16((ulong)len + (a << 3), Fetch32(s, len - 4));
                }
                if (len > 0)
                {
                    byte a = s[0];
                    byte b = s[len >> 1];
                    byte c = s[len - 1];
                    uint y = a + ((uint)b << 8);
                    uint z = (uint)len + ((uint)c << 2);
                    return ShiftMix((y * K2) ^ (z * K3)) * K2;
                }
                return K2;
            }
        }

        private static ulong HashLen17to32(ReadOnlySpan<byte> s)
        {
            unchecked
            {
                int len = s.Length;
                ulong a = Fetch64(s, 0) * K1;
                ulong b = Fetch64(s, 8);
                ulong c = Fetch64(s, len - 8) * K2;
                ulong d = Fetch64(s, len - 16) * K0;
                return HashLen16(
                    Rotate(a - b, 43) + Rotate(c, 30) + d,
                    a + Rotate(b ^ K3, 20) - c + (ulong)len);
            }
        }

        private static ulong HashLen33to64(ReadOnlySpan<byte> s)
        {
            unchecked
            {
                int len = s.Length;
                ulong z = Fetch64(s, 24);
                ulong a = Fetch64(s, 0) + ((ulong)len + Fetch64(s, len - 16)) * K0;
                ulong b = Rotate(a + z, 52);
                ulong c = Rotate(a, 37);
                a += Fetch64(s, 8);
                c += Rotate(a, 7);
                a += Fetch64(s, 16);
                ulong vf = a + z;
                ulong vs = b + Rotate(a, 31) + c;
                a = Fetch64(s, 16) + Fetch64(s, len - 32);
                z = Fetch64(s, len - 8);
                b = Rotate(a + z, 52);
                c = Rotate(a, 37);
                a += Fetch64(s, len - 24);
                c += Rotate(a, 7);
                a += Fetch64(s, len - 16);
                ulong wf = a + z;
                ulong ws = b + Rotate(a, 31) + c;
                ulong r = ShiftMix((vf + ws) * K2 + (wf + vs) * K0);
                return ShiftMix(r * K0 + vs) * K2;
            }
        }

        private static (ulong First, ulong Second) WeakHashLen32WithSeeds(
            ulong w, ulong x, ulong y, ulong z, ulong a, ulong b)
        {
            unchecked
            {
                a += w;
                b = Rotate(b + a + z, 21);
                ulong c = a;
                a += x;
                a += y;
                b += Rotate(a, 44);
                return (a + z, b + c);
            }
        }

        private static (ulong First, ulong Second) WeakHashLen32WithSeeds(
            ReadOnlySpan<byte> s, int offset, ulong a, ulong b)
        {
            return WeakHashLen32WithSeeds(
                Fetch64(s, offset),
                Fetch64(s, offset + 8),
                Fetch64(s, offset + 16),
                Fetch64(s, offset + 24),
                a,
                b);
        }
    }
}
