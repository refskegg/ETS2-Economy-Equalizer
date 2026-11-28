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
                dto.From = SanitizePortName(dto.From);
                dto.To = SanitizePortName(dto.To);
            }
            return list;
        }

        public static void ScanAll(FerrySettings ferrySettings)
        {
            FerryScanResult result = ScanAllToResult(ferrySettings.ModFolderPath);
            ferrySettings.ApplyScanResult(result);
        }

        public static FerryScanResult ScanAllToResult(string? modFolderPath)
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

            int vanillaCount = dict.Count;
            int skippedArchives = 0;

            // Stage B: Read-Only scan of external mod archives in ModFolderPath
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
                    try
                    {
                        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        if (!HasZipSignature(fs))
                        {
                            // HashFS (SCS#) or non-ZIP archive -> skip silently
                            skippedArchives++;
                            continue;
                        }

                        fs.Position = 0;
                        using var archive = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

                        // Exclude our own exported ETS2EE mods
                        var manifestEntry = archive.Entries.FirstOrDefault(e =>
                            e.FullName.Replace('\\', '/').TrimStart('/')
                                .Equals("manifest.sii", StringComparison.OrdinalIgnoreCase));

                        if (manifestEntry != null)
                        {
                            string manifestText = ReadEntryText(manifestEntry);
                            if (manifestText.Contains("(Tool by refskegg)", StringComparison.OrdinalIgnoreCase) ||
                                manifestText.Contains("# ETS2EE_META_V1:", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                        }

                        // Pass 1: Port definitions (def/ferry/<name>.sui or .sii, excluding connection/)
                        foreach (var entry in archive.Entries)
                        {
                            try
                            {
                                string normPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                                if (!normPath.StartsWith("def/ferry/", StringComparison.OrdinalIgnoreCase) ||
                                    normPath.StartsWith("def/ferry/connection/", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                if (!normPath.EndsWith(".sui", StringComparison.OrdinalIgnoreCase) &&
                                    !normPath.EndsWith(".sii", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                string text = ReadEntryText(entry);
                                string stripped = StripSiiComments(text);
                                Match idMatch = Regex.Match(stripped, @"(?m)^[ \t]*ferry_data[ \t]*:[ \t]*ferry\.(?<id>[a-zA-Z0-9_]+)");
                                if (!idMatch.Success) continue;

                                string portId = idMatch.Groups["id"].Value;
                                Match nameMatch = Regex.Match(stripped, @"(?m)^[ \t]*ferry_name[ \t]*:[ \t]*""(?<name>[^""]+)""");
                                Match typeMatch = Regex.Match(stripped, @"(?m)^[ \t]*transport_type[ \t]*:[ \t]*""?(?<type>[a-zA-Z0-9_]+)""?");

                                string portName = nameMatch.Success
                                    ? SanitizePortName(nameMatch.Groups["name"].Value)
                                    : string.Empty;
                                if (string.IsNullOrEmpty(portName))
                                    portName = ResolvePortName(portId, portCatalog);

                                string portType = typeMatch.Success
                                    ? typeMatch.Groups["type"].Value.ToLowerInvariant()
                                    : "ferry";

                                portCatalog[portId] = (portName, portType);
                            }
                            catch
                            {
                                // Skip single unreadable/encrypted entry without aborting the archive scan
                            }
                        }

                        // Pass 2: Connection definitions (def/ferry/connection/*.sii or .sui)
                        string modFileName = Path.GetFileName(filePath);
                        foreach (var entry in archive.Entries)
                        {
                            try
                            {
                                string normPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                                if (!normPath.StartsWith("def/ferry/connection/", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                if (!normPath.EndsWith(".sii", StringComparison.OrdinalIgnoreCase) &&
                                    !normPath.EndsWith(".sui", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                string rawText = ReadEntryText(entry);
                                foreach (var parsed in ParseConnectionsFromText(rawText, normPath, modFileName, portCatalog))
                                {
                                    dict[parsed.Id] = parsed;
                                }
                            }
                            catch
                            {
                                // Skip single unreadable/encrypted entry without aborting the archive scan
                            }
                        }
                    }
                    catch
                    {
                        skippedArchives++;
                    }
                }
            }

            var sorted = dict.Values
                .OrderBy(c => c.From, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.To, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new FerryScanResult
            {
                Connections = sorted,
                VanillaCount = vanillaCount,
                ModRouteCount = sorted.Count(c => !string.Equals(c.Source, "Vanilla", StringComparison.OrdinalIgnoreCase)),
                SkippedArchivesCount = skippedArchives
            };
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
            Span<byte> header = stackalloc byte[4];
            int read = stream.Read(header);
            return read == 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;
        }

        private static string ReadEntryText(ZipArchiveEntry entry)
        {
            using Stream s = entry.Open();
            using var reader = new StreamReader(s, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private static string ResolvePortName(string portId, IReadOnlyDictionary<string, (string Name, string Type)>? portCatalog)
        {
            if (string.IsNullOrWhiteSpace(portId)) return "?";
            if (portCatalog != null && portCatalog.TryGetValue(portId, out var info) && !string.IsNullOrWhiteSpace(info.Name))
                return info.Name;
            if (FallbackPortNames.TryGetValue(portId, out string? fallback))
                return fallback;

            string clean = portId.Replace('_', ' ');
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(clean.ToLowerInvariant());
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
