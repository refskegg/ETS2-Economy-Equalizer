using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ETS2_ModTool
{
    public static class FerryScannerService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly Dictionary<string, string> FallbackPortNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["gedser"] = "Gedser",
            ["trelleborg"] = "Trelleborg",
            ["roscoff"] = "Roscoff",
            ["tunnel_c"] = "Calais (Eurotunnel)",
            ["tunnel_d"] = "Folkestone (Eurotunnel)",
            ["travemunde_p"] = "Travemünde"
        };

        private static readonly Dictionary<string, string> PortDisplayAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            // Häfen mit abweichendem bekannten Stadtnamen (Vanilla, DLCs & verbreitete Map-Mods)
            ["europoort"]        = "Europoort (Rotterdam)",
            ["hoek_van_holland"] = "Hoek van Holland (Rotterdam)",
            ["hoek"]             = "Hoek van Holland (Rotterdam)",
            ["ijmuiden"]         = "IJmuiden (Amsterdam)",
            ["tyne"]             = "Tyne (Newcastle)",
            ["travemunde"]       = "Travemünde (Lübeck)",
            ["travemunde_p"]     = "Travemünde (Lübeck)",
            ["priwall"]          = "Priwall (Travemünde / Lübeck)",
            ["kapellskar"]       = "Kapellskär (Stockholm)",
            ["nynashamn"]        = "Nynäshamn (Stockholm)",
            ["naantali"]         = "Naantali (Turku)",
            ["paldiski"]         = "Paldiski (Tallinn)",
            ["tunnel_c"]         = "Calais (Eurotunnel)",
            ["tunnel_d"]         = "Folkestone (Eurotunnel)",
            ["zeebrugge"]        = "Zeebrugge (Brügge)",
            ["birkenhead"]       = "Birkenhead (Liverpool)",
            ["cairnryan"]        = "Cairnryan (Stranraer)",
            ["ouistreham"]       = "Ouistreham (Caen)",
            ["mukran"]           = "Mukran (Sassnitz / Rügen)",
            ["rodby"]            = "Rødbyhavn (Rødby)",
            ["rodbyhavn"]        = "Rødbyhavn (Rødby)",

            // Griechische Häfen (Greece DLC – Original + lateinische Suchbegriffe)
            ["piraeus"]          = "Πειραιάς (Piraeus / Athen)",
            ["patras"]           = "Πάτρα (Patras)",
            ["patras_b"]         = "Πάτρα (Patras)",
            ["igoumenitsa"]      = "Ηγουμενίτσα (Igoumenitsa)",
            ["igoumenitsb"]      = "Ηγουμενίτσα (Igoumenitsa)",
            ["heraklion"]        = "Ηράκλειο (Heraklion / Kreta)",
            ["chania"]           = "Χανιά (Chania / Kreta)",
            ["chania_b"]         = "Χανιά (Chania / Kreta)",
            ["rhodes"]           = "Ρόδος (Rhodos / Rhodes)",
            ["mitilini"]         = "Μυτιλήνη (Mytilini / Lesbos)",
            ["mitilini_b"]       = "Μυτιλήνη (Mytilini / Lesbos)",
            ["chios"]            = "Χίος (Chios)",
            ["chios_b"]          = "Χίος (Chios)",
            ["kavala"]           = "Καβάλα (Kavala)",
            ["kalamata"]         = "Καλαμάτα (Kalamata)",
            ["argostoli"]        = "Αργοστόλι (Argostoli / Kefalonia)",
            ["lixouri"]          = "Ληξούρι (Lixouri / Kefalonia)"
        };

        private static readonly Regex LocTokenRegex = new(@"@@([^@]+)@@", RegexOptions.Compiled);
        private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);

        public static List<FerryTemplateDto> LoadVanillaConnections()
        {
            using Stream? stream = OpenEmbeddedResourceStream("Data.vanilla_ferries.json");
            if (stream == null) return new List<FerryTemplateDto>();

            using var reader = new StreamReader(stream, Encoding.UTF8);
            string json = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(json)) return new List<FerryTemplateDto>();

            var list = JsonSerializer.Deserialize<List<FerryTemplateDto>>(json, JsonOptions)
                       ?? new List<FerryTemplateDto>();
            foreach (var dto in list)
            {
                dto.From = EnrichPortDisplayName(dto.FromId, dto.From);
                dto.To = EnrichPortDisplayName(dto.ToId, dto.To);
            }
            return list;
        }

        public static string TryDetectEts2GameFolder()
        {
            var candidateLibs = new List<string>();

            try
            {
                string? steamPath =
                    Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string ??
                    Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "SteamPath", null) as string;

                if (!string.IsNullOrWhiteSpace(steamPath))
                {
                    steamPath = steamPath.Replace('/', '\\');
                    candidateLibs.Add(steamPath);

                    string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdfPath))
                    {
                        string vdfContent = File.ReadAllText(vdfPath, Encoding.UTF8);
                        foreach (Match m in Regex.Matches(vdfContent, @"""path""\s*""(?<p>[^""]+)"""))
                        {
                            string lib = m.Groups["p"].Value.Replace(@"\\", @"\");
                            if (!string.IsNullOrWhiteSpace(lib))
                                candidateLibs.Add(lib);
                        }
                    }
                }
            }
            catch
            {
                // Registry or VDF read may fail in sandboxed environments
            }

            foreach (string lib in candidateLibs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string ets2Dir = Path.Combine(lib, "steamapps", "common", "Euro Truck Simulator 2");
                if (IsValidEts2GameFolder(ets2Dir))
                    return ets2Dir;
            }

            string[] commonFallbacks =
            {
                @"C:\Program Files (x86)\Steam\steamapps\common\Euro Truck Simulator 2",
                @"C:\Program Files\Steam\steamapps\common\Euro Truck Simulator 2",
                @"D:\SteamLibrary\steamapps\common\Euro Truck Simulator 2",
                @"E:\SteamLibrary\steamapps\common\Euro Truck Simulator 2"
            };

            foreach (string dir in commonFallbacks)
            {
                if (IsValidEts2GameFolder(dir))
                    return dir;
            }

            return string.Empty;
        }

        private static bool IsValidEts2GameFolder(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return false;
            return File.Exists(Path.Combine(dir, "def.scs")) || File.Exists(Path.Combine(dir, "base.scs"));
        }

        public static void ScanAll(FerrySettings ferrySettings)
        {
            FerryScanResult result = ScanAllToResult(ferrySettings.ModFolderPath, ferrySettings.GameFolderPath);
            ferrySettings.ApplyScanResult(result);
        }

        public static FerryScanResult ScanAllToResult(string? modFolderPath, string? gameFolderPath = null)
        {
            var dict = new Dictionary<string, FerryTemplateDto>(StringComparer.OrdinalIgnoreCase);
            var portCatalog = new Dictionary<string, (string Name, string Type)>(StringComparer.OrdinalIgnoreCase);

            // Stage A: Embedded Vanilla Base Database
            List<FerryTemplateDto> vanillaList = LoadVanillaConnections();
            foreach (var dto in vanillaList)
            {
                if (string.IsNullOrWhiteSpace(dto.Id)) continue;
                dict[dto.Id] = dto;

                if (!string.IsNullOrWhiteSpace(dto.FromId) && !string.IsNullOrWhiteSpace(dto.From))
                    portCatalog[dto.FromId] = (dto.From, dto.Type);
                if (!string.IsNullOrWhiteSpace(dto.ToId) && !string.IsNullOrWhiteSpace(dto.To))
                    portCatalog[dto.ToId] = (dto.To, dto.Type);
            }

            int skippedArchives = 0;
            int encryptedArchives = 0;
            int hashFsArchivesRead = 0;
            int gameArchivesRead = 0;
            var skippedArchiveList = new List<SkippedArchiveInfo>();

            // Stage B: Optional local ETS2 game archives (def.scs -> base.scs -> dlc_*.scs)
            if (!string.IsNullOrWhiteSpace(gameFolderPath) && Directory.Exists(gameFolderPath))
            {
                var gameArchives = new List<(string FilePath, string SourceName)>();

                string defScs = Path.Combine(gameFolderPath, "def.scs");
                if (File.Exists(defScs)) gameArchives.Add((defScs, "Vanilla"));

                string baseScs = Path.Combine(gameFolderPath, "base.scs");
                if (File.Exists(baseScs)) gameArchives.Add((baseScs, "Vanilla"));

                try
                {
                    var dlcFiles = Directory.GetFiles(gameFolderPath, "dlc_*.scs", SearchOption.TopDirectoryOnly)
                        .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
                    foreach (string dlcPath in dlcFiles)
                    {
                        gameArchives.Add((dlcPath, FormatDlcSourceName(Path.GetFileName(dlcPath))));
                    }
                }
                catch
                {
                    // Ignore inaccessible DLC directory listing
                }

                foreach (var (archivePath, sourceName) in gameArchives)
                {
                    try
                    {
                        if (HashFsReader.TryOpen(archivePath, out var hfs) == HashFsOpenStatus.Success && hfs != null)
                        {
                            using (hfs)
                            {
                                gameArchivesRead++;
                                ScanHashFsArchive(hfs, sourceName, portCatalog, dict, out _);
                            }
                        }
                    }
                    catch
                    {
                        // Silently skip unreadable game archive without affecting fallback
                    }
                }
            }

            // Stage C: Read-Only scan of external mod archives in ModFolderPath
            if (!string.IsNullOrWhiteSpace(modFolderPath) && Directory.Exists(modFolderPath))
            {
                string[] archiveFiles;
                try
                {
                    archiveFiles = Directory.GetFiles(modFolderPath, "*.*", SearchOption.TopDirectoryOnly)
                        .Where(f => f.EndsWith(".scs", StringComparison.OrdinalIgnoreCase)
                                 || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                }
                catch
                {
                    archiveFiles = Array.Empty<string>();
                }

                foreach (string filePath in archiveFiles)
                {
                    string modFileName = Path.GetFileName(filePath);
                    try
                    {
                        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        if (HasZipSignature(fs))
                        {
                            fs.Position = 0;
                            try
                            {
                                using var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

                                var manifestEntry = archive.Entries.FirstOrDefault(e =>
                                    e.FullName.Replace('\\', '/').TrimStart('/')
                                        .Equals("manifest.sii", StringComparison.OrdinalIgnoreCase));

                                if (manifestEntry != null &&
                                    TryReadZipEntryText(manifestEntry, out string manifestText, out _) &&
                                    IsOwnExportedModManifest(manifestText))
                                {
                                    continue;
                                }

                                int encryptedEntryHits = 0;
                                int addedRoutes = 0;

                                // Pass 1: Port definitions
                                foreach (var entry in archive.Entries)
                                {
                                    try
                                    {
                                        string normPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                                        if (!IsFerryPortDefinitionPath(normPath)) continue;

                                        if (!TryReadZipEntryText(entry, out string text, out bool isEnc))
                                        {
                                            if (isEnc) encryptedEntryHits++;
                                            continue;
                                        }
                                        ProcessPortDefinitionText(text, portCatalog);
                                    }
                                    catch
                                    {
                                        // Skip single unreadable/encrypted entry
                                    }
                                }

                                // Pass 2: Connection definitions
                                foreach (var entry in archive.Entries)
                                {
                                    try
                                    {
                                        string normPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                                        if (!IsFerryConnectionDefinitionPath(normPath)) continue;

                                        if (!TryReadZipEntryText(entry, out string rawText, out bool isEnc))
                                        {
                                            if (isEnc) encryptedEntryHits++;
                                            continue;
                                        }

                                        foreach (var parsed in ParseConnectionsFromText(rawText, normPath, modFileName, portCatalog))
                                        {
                                            dict[parsed.Id] = parsed;
                                            addedRoutes++;
                                        }
                                    }
                                    catch
                                    {
                                        // Skip single unreadable/encrypted entry
                                    }
                                }

                                if (encryptedEntryHits > 0 && addedRoutes == 0)
                                {
                                    encryptedArchives++;
                                    skippedArchives++;
                                    skippedArchiveList.Add(new SkippedArchiveInfo(
                                        modFileName,
                                        "Verschlüsselt / gesperrt",
                                        "Encrypted / locked"));
                                }
                            }
                            catch
                            {
                                encryptedArchives++;
                                skippedArchives++;
                                skippedArchiveList.Add(new SkippedArchiveInfo(
                                    modFileName,
                                    "Verschlüsselt / gesperrt oder defekt",
                                    "Encrypted / locked or corrupted"));
                            }
                        }
                        else if (HashFsReader.HasHashFsSignature(fs))
                        {
                            HashFsOpenStatus status = HashFsReader.TryOpen(fs, leaveOpen: true, out var hfs);
                            if (status == HashFsOpenStatus.Success && hfs != null)
                            {
                                using (hfs)
                                {
                                    hashFsArchivesRead++;

                                    string? manifestText = hfs.TryReadTextFile("manifest.sii", out _);
                                    if (!string.IsNullOrEmpty(manifestText) && IsOwnExportedModManifest(manifestText))
                                        continue;

                                    int addedRoutes = ScanHashFsArchive(hfs, modFileName, portCatalog, dict, out int encryptedEntryHits);
                                    if ((hfs.HasEncryptedEntries || encryptedEntryHits > 0) && addedRoutes == 0)
                                    {
                                        encryptedArchives++;
                                        skippedArchives++;
                                        skippedArchiveList.Add(new SkippedArchiveInfo(
                                            modFileName,
                                            "Verschlüsselt / gesperrt",
                                            "Encrypted / locked"));
                                    }
                                }
                            }
                            else if (status == HashFsOpenStatus.EncryptedOrLocked)
                            {
                                encryptedArchives++;
                                skippedArchives++;
                                skippedArchiveList.Add(new SkippedArchiveInfo(
                                    modFileName,
                                    "Verschlüsselt / gesperrt",
                                    "Encrypted / locked"));
                            }
                            else
                            {
                                skippedArchives++;
                                skippedArchiveList.Add(new SkippedArchiveInfo(
                                    modFileName,
                                    "Unbekanntes Format oder defektes Archiv",
                                    "Unknown format or corrupted archive"));
                            }
                        }
                        else
                        {
                            // Unknown signature (e.g. fully AES-encrypted container)
                            encryptedArchives++;
                            skippedArchives++;
                            skippedArchiveList.Add(new SkippedArchiveInfo(
                                modFileName,
                                "Verschlüsselt / gesperrt",
                                "Encrypted / locked"));
                        }
                    }
                    catch
                    {
                        skippedArchives++;
                        skippedArchiveList.Add(new SkippedArchiveInfo(
                            modFileName,
                            "Unbekanntes Format oder defektes Archiv",
                            "Unknown format or corrupted archive"));
                    }
                }
            }

            var sorted = dict.Values
                .OrderBy(c => c.From, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.To, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var sortedSkipped = skippedArchiveList
                .OrderBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new FerryScanResult
            {
                Connections = sorted,
                VanillaCount = sorted.Count(c => FerrySettings.IsVanillaOrDlcSource(c.Source)),
                ModRouteCount = sorted.Count(c => !FerrySettings.IsVanillaOrDlcSource(c.Source)),
                SkippedArchivesCount = skippedArchives,
                EncryptedArchivesCount = encryptedArchives,
                HashFsArchivesReadCount = hashFsArchivesRead,
                GameArchivesReadCount = gameArchivesRead,
                SkippedArchives = sortedSkipped
            };
        }

        private static int ScanHashFsArchive(
            HashFsReader hfs,
            string sourceName,
            Dictionary<string, (string Name, string Type)> portCatalog,
            Dictionary<string, FerryTemplateDto> dict,
            out int encryptedEntryHits)
        {
            encryptedEntryHits = 0;
            int addedRoutes = 0;

            // Pass 1: Port definitions (def/ferry/*.sui or .sii)
            var ferryListing = hfs.TryGetDirectoryListing("def/ferry");
            if (ferryListing != null)
            {
                foreach (string fileName in ferryListing.Value.Files)
                {
                    if (!fileName.EndsWith(".sui", StringComparison.OrdinalIgnoreCase) &&
                        !fileName.EndsWith(".sii", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string? text = hfs.TryReadTextFile($"def/ferry/{fileName}", out bool isEnc);
                    if (isEnc) encryptedEntryHits++;
                    if (!string.IsNullOrEmpty(text))
                        ProcessPortDefinitionText(text, portCatalog);
                }
            }

            // Pass 2: Connection definitions (def/ferry/connection/**)
            foreach (string relPath in hfs.EnumerateFilesRecursive("def/ferry/connection"))
            {
                if (!relPath.EndsWith(".sii", StringComparison.OrdinalIgnoreCase) &&
                    !relPath.EndsWith(".sui", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? rawText = hfs.TryReadTextFile(relPath, out bool isEnc);
                if (isEnc) encryptedEntryHits++;
                if (string.IsNullOrEmpty(rawText)) continue;

                foreach (var parsed in ParseConnectionsFromText(rawText, relPath, sourceName, portCatalog))
                {
                    dict[parsed.Id] = parsed;
                    addedRoutes++;
                }
            }

            return addedRoutes;
        }

        private static void ProcessPortDefinitionText(
            string text,
            Dictionary<string, (string Name, string Type)> portCatalog)
        {
            string stripped = StripSiiComments(text);
            Match idMatch = Regex.Match(stripped, @"(?m)^[ \t]*ferry_data[ \t]*:[ \t]*ferry\.(?<id>[a-zA-Z0-9_]+)");
            if (!idMatch.Success) return;

            string portId = idMatch.Groups["id"].Value;
            Match nameMatch = Regex.Match(stripped, @"(?m)^[ \t]*ferry_name[ \t]*:[ \t]*""(?<name>[^""]+)""");
            Match typeMatch = Regex.Match(stripped, @"(?m)^[ \t]*transport_type[ \t]*:[ \t]*""?(?<type>[a-zA-Z0-9_]+)""?");

            string portName = nameMatch.Success
                ? EnrichPortDisplayName(portId, nameMatch.Groups["name"].Value)
                : ResolvePortName(portId, portCatalog);

            string portType = typeMatch.Success
                ? typeMatch.Groups["type"].Value.ToLowerInvariant()
                : "ferry";

            portCatalog[portId] = (portName, portType);
        }

        private static bool IsOwnExportedModManifest(string manifestText) =>
            manifestText.Contains("(Tool by refskegg)", StringComparison.OrdinalIgnoreCase) ||
            manifestText.Contains("# ETS2EE_META_V1:", StringComparison.OrdinalIgnoreCase);

        private static bool IsFerryPortDefinitionPath(string normPath) =>
            normPath.StartsWith("def/ferry/", StringComparison.OrdinalIgnoreCase) &&
            !normPath.StartsWith("def/ferry/connection/", StringComparison.OrdinalIgnoreCase) &&
            (normPath.EndsWith(".sui", StringComparison.OrdinalIgnoreCase) ||
             normPath.EndsWith(".sii", StringComparison.OrdinalIgnoreCase));

        private static bool IsFerryConnectionDefinitionPath(string normPath) =>
            normPath.StartsWith("def/ferry/connection/", StringComparison.OrdinalIgnoreCase) &&
            (normPath.EndsWith(".sii", StringComparison.OrdinalIgnoreCase) ||
             normPath.EndsWith(".sui", StringComparison.OrdinalIgnoreCase));

        private static string FormatDlcSourceName(string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            if (stem.StartsWith("dlc_", StringComparison.OrdinalIgnoreCase))
                stem = stem.Substring(4);
            return $"DLC ({stem})";
        }

        internal static string StripSiiComments(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            var sb = new StringBuilder(text.Length);
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                if (inQuotes)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < text.Length)
                    {
                        sb.Append(text[++i]);
                    }
                    else if (c == '"')
                    {
                        inQuotes = false;
                    }
                    continue;
                }

                if (c == '"')
                {
                    inQuotes = true;
                    sb.Append(c);
                    continue;
                }

                // Block comment /* ... */ (preserve newlines for line-anchored regexes)
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i += 2;
                    while (i < text.Length)
                    {
                        if (text[i] == '\n')
                        {
                            sb.Append('\n');
                        }
                        else if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')
                        {
                            i++;
                            break;
                        }
                        i++;
                    }
                    continue;
                }

                // Line comment // or #
                if (c == '#' || (c == '/' && i + 1 < text.Length && text[i + 1] == '/'))
                {
                    while (i < text.Length && text[i] != '\r' && text[i] != '\n')
                    {
                        i++;
                    }
                    if (i < text.Length)
                    {
                        sb.Append(text[i]);
                    }
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        public static List<FerryTemplateDto> ParseConnectionsFromText(
            string rawText,
            string relativePath,
            string source,
            IReadOnlyDictionary<string, (string Name, string Type)>? portCatalog = null)
        {
            var results = new List<FerryTemplateDto>();
            if (string.IsNullOrWhiteSpace(rawText)) return results;

            string stripped = StripSiiComments(rawText);
            MatchCollection blockMatches = Regex.Matches(stripped, @"(?m)^[ \t]*ferry_connection[ \t]*:[ \t]*(?<id>[a-zA-Z0-9_.]+)\s*\{(?<body>[^}]*)\}");

            foreach (Match bm in blockMatches)
            {
                string id = bm.Groups["id"].Value;
                string body = bm.Groups["body"].Value;

                Match priceMatch = Regex.Match(body, @"(?m)^[ \t]*price[ \t]*:[ \t]*(?<val>[0-9]+)");
                Match priceBusMatch = Regex.Match(body, @"(?m)^[ \t]*price_bus[ \t]*:[ \t]*(?<val>[0-9]+)");
                Match timeMatch = Regex.Match(body, @"(?m)^[ \t]*time[ \t]*:[ \t]*(?<val>[0-9]+)");
                Match distMatch = Regex.Match(body, @"(?m)^[ \t]*distance[ \t]*:[ \t]*(?<val>[0-9]+)");

                // Blöcke ohne direkte price- UND ohne time-Definition (z. B. reine @include-Wrapper) überspringen,
                // um keine fehlerhaften 0 € / 1 min Geister-Routen zu erzeugen.
                if (!priceMatch.Success && !timeMatch.Success)
                    continue;

                string[] parts = id.Split('.');
                string fromId = parts.Length >= 2 ? parts[1] : string.Empty;
                string toId = parts.Length >= 3 ? parts[2] : string.Empty;

                string fromName = ResolvePortName(fromId, portCatalog);
                string toName = ResolvePortName(toId, portCatalog);

                bool isTrain =
                    (portCatalog != null && portCatalog.TryGetValue(fromId, out var fromInfo) && fromInfo.Type == "train") ||
                    (portCatalog != null && portCatalog.TryGetValue(toId, out var toInfo) && toInfo.Type == "train") ||
                    id.Contains("tunnel", StringComparison.OrdinalIgnoreCase) ||
                    id.Contains("train", StringComparison.OrdinalIgnoreCase) ||
                    id.Contains("shuttle", StringComparison.OrdinalIgnoreCase);

                int price = priceMatch.Success && int.TryParse(priceMatch.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) ? p : 0;
                int? priceBus = priceBusMatch.Success && int.TryParse(priceBusMatch.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pb) ? pb : null;
                int time = timeMatch.Success && int.TryParse(timeMatch.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t) ? Math.Max(1, t) : 1;
                int dist = distMatch.Success && int.TryParse(distMatch.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) ? d : 0;

                results.Add(new FerryTemplateDto
                {
                    Id = id,
                    RelativePath = relativePath,
                    From = fromName,
                    To = toName,
                    FromId = fromId,
                    ToId = toId,
                    Type = isTrain ? "train" : "ferry",
                    VanillaPrice = price,
                    VanillaPriceBus = priceBus,
                    VanillaTime = time,
                    VanillaDistance = dist,
                    Source = source,
                    RawContent = rawText
                });
            }

            return results;
        }

        private static bool HasZipSignature(Stream stream)
        {
            if (stream.Length < 4) return false;
            long prev = stream.Position;
            try
            {
                stream.Position = 0;
                Span<byte> header = stackalloc byte[4];
                int read = stream.Read(header);
                return read == 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;
            }
            finally
            {
                stream.Position = prev;
            }
        }

        private static bool TryReadZipEntryText(ZipArchiveEntry entry, out string text, out bool isEncrypted)
        {
            text = string.Empty;
            isEncrypted = false;
            using Stream s = entry.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            byte[] bytes = ms.ToArray();
            if (HashFsReader.IsBinaryOrEncryptedSii(bytes))
            {
                isEncrypted = true;
                return false;
            }
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            else
                text = Encoding.UTF8.GetString(bytes);
            return true;
        }

        private static string ResolvePortName(string portId, IReadOnlyDictionary<string, (string Name, string Type)>? portCatalog)
        {
            if (string.IsNullOrWhiteSpace(portId)) return "?";
            string? resolvedName = null;
            if (portCatalog != null && portCatalog.TryGetValue(portId, out var info) && !string.IsNullOrWhiteSpace(info.Name))
                resolvedName = info.Name;
            else if (FallbackPortNames.TryGetValue(portId, out string? fallback))
                resolvedName = fallback;

            return EnrichPortDisplayName(portId, resolvedName);
        }

        public static string EnrichPortDisplayName(string? portId, string? rawName)
        {
            string sanitized = SanitizePortName(rawName);
            if (!string.IsNullOrWhiteSpace(portId) &&
                PortDisplayAliases.TryGetValue(portId.Trim(), out string? alias))
            {
                // Wenn ein Mod bereits einen eigenen Klammerzusatz geliefert hat, diesen nicht doppelt ergänzen
                if (!string.IsNullOrEmpty(sanitized) && sanitized.Contains('(', StringComparison.Ordinal))
                    return sanitized;
                return alias;
            }

            if (!string.IsNullOrEmpty(sanitized))
                return sanitized;

            if (!string.IsNullOrWhiteSpace(portId))
            {
                string clean = portId.Replace('_', ' ');
                return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(clean.ToLowerInvariant());
            }

            return "?";
        }

        public static string SanitizePortName(string? rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return string.Empty;

            string cleaned = rawName.Trim()
                .Replace("TravemÃ¼nde", "Travemünde")
                .Replace("Ã¼", "ü")
                .Replace("Ã¤", "ä")
                .Replace("Ã¶", "ö")
                .Replace("ÃŸ", "ß");

            bool hadTokens = cleaned.Contains("@@", StringComparison.Ordinal);
            if (hadTokens)
            {
                cleaned = LocTokenRegex.Replace(cleaned, match =>
                {
                    string inner = match.Groups[1].Value.Replace('_', ' ').Trim();
                    inner = MultiSpaceRegex.Replace(inner, " ");
                    return string.IsNullOrEmpty(inner)
                        ? string.Empty
                        : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(inner.ToLowerInvariant());
                });

                // Fallback für unvollständige/verwaiste "@@"
                if (cleaned.Contains("@@", StringComparison.Ordinal))
                {
                    cleaned = cleaned.Replace("@@", string.Empty).Replace('_', ' ').Trim();
                    cleaned = MultiSpaceRegex.Replace(cleaned, " ");
                    if (!string.IsNullOrEmpty(cleaned))
                        cleaned = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cleaned.ToLowerInvariant());
                }
            }

            return MultiSpaceRegex.Replace(cleaned, " ").Trim();
        }

        private static Stream? OpenEmbeddedResourceStream(string relativeResourcePath)
        {
            var assembly = Assembly.GetExecutingAssembly();

            Stream? stream = assembly.GetManifestResourceStream($"ETS2_ModTool.{relativeResourcePath}")
                          ?? assembly.GetManifestResourceStream($"ETS2EE.{relativeResourcePath}");

            if (stream != null)
                return stream;

            string? matchedName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("." + relativeResourcePath, StringComparison.OrdinalIgnoreCase)
                                  || n.Equals(relativeResourcePath, StringComparison.OrdinalIgnoreCase));

            return matchedName != null ? assembly.GetManifestResourceStream(matchedName) : null;
        }
    }
}
