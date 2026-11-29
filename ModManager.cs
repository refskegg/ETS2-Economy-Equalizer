using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ETS2_ModTool
{
    public class ModManager
    {
        public ModSettings ImportMod(string filePath, string tempFolder, out ModMetadata? importedMeta)
        {
            ModSettings settings = new ModSettings();
            importedMeta = null;
            
            if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            Directory.CreateDirectory(tempFolder);
            ZipFile.ExtractToDirectory(filePath, tempFolder);

            // Parse manifest (restore mod name, author & ETS2EE metadata)
            string manifestPath = Path.Combine(tempFolder, "manifest.sii");
            bool hasMetaV1 = false;
            if (File.Exists(manifestPath))
            {
                string manifestText = File.ReadAllText(manifestPath);
                importedMeta = new ModMetadata();

                Match nameMatch = Regex.Match(manifestText, @"display_name:\s*""(?<val>[^""]+)""");
                if (nameMatch.Success) importedMeta.PackageName = nameMatch.Groups["val"].Value;

                Match authorMatch = Regex.Match(manifestText, @"author:\s*""(?<val>[^""]+)""");
                if (authorMatch.Success)
                {
                    string rawAuthor = authorMatch.Groups["val"].Value;
                    importedMeta.Author = rawAuthor.Replace(" (Tool by refskegg)", "").Trim();
                }

                Match metaMatch = Regex.Match(manifestText, @"^#\s*ETS2EE_META_V1:\s*(?<json>[^\r\n]+)", RegexOptions.Multiline);
                if (metaMatch.Success)
                {
                    try
                    {
                        var jsonBuilder = new StringBuilder(metaMatch.Groups["json"].Value.Trim());
                        foreach (Match contMatch in Regex.Matches(manifestText, @"^#\s*ETS2EE_META_V1_CONT:\s*(?<chunk>[^\r\n]+)", RegexOptions.Multiline))
                        {
                            jsonBuilder.Append(contMatch.Groups["chunk"].Value.Trim());
                        }

                        var metaDto = JsonSerializer.Deserialize<ManifestMetaV1>(
                            jsonBuilder.ToString(),
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (metaDto?.Ferries != null)
                        {
                            settings.Ferries.CopyStateFrom(metaDto.Ferries);
                            hasMetaV1 = true;
                        }
                    }
                    catch
                    {
                        // Ignore malformed metadata comment and allow fallback
                    }
                }
            }

            // 1. Bank
            string bankPath = Path.Combine(tempFolder, "def", "bank_data.sii");
            if (File.Exists(bankPath)) settings.Bank.Import(File.ReadAllText(bankPath));

            // 2. Damage
            string damagePath = Path.Combine(tempFolder, "def", "damage_data.sii");
            if (File.Exists(damagePath)) settings.Damage.Import(File.ReadAllText(damagePath));

            // 3. Economy
            string economyPath = Path.Combine(tempFolder, "def", "economy_data.sii");
            if (File.Exists(economyPath)) settings.Economy.Import(File.ReadAllText(economyPath));

            // 4. Police
            string policePath = Path.Combine(tempFolder, "def", "police_data.sii");
            if (File.Exists(policePath)) settings.Police.Import(File.ReadAllText(policePath));

            // 5. Service & Workshop
            string servicePath = Path.Combine(tempFolder, "def", "service_data.sii");
            if (File.Exists(servicePath)) settings.Service.Import(File.ReadAllText(servicePath));

            // 6. Driver Skills (Truck + Bus)
            string skillPath = Path.Combine(tempFolder, "def", "skill_data.sii");
            if (File.Exists(skillPath))
            {
                string skillContent = File.ReadAllText(skillPath);
                settings.Skills.Import(skillContent);
                settings.Coaches.ImportBusSkills(skillContent);
            }

            // 7. Special Events
            string sePath = Path.Combine(tempFolder, "def", "special_event_data.sii");
            if (File.Exists(sePath)) settings.SpecialEvents.Import(File.ReadAllText(sePath));

            // 8. Used Vehicles
            string usedPath = Path.Combine(tempFolder, "def", "used_vehicle_config.sii");
            string usedAltPath = Path.Combine(tempFolder, "def", "used_vehicle_assortment_config.sii");
            if (File.Exists(usedPath)) settings.UsedVehicles.Import(File.ReadAllText(usedPath));
            else if (File.Exists(usedAltPath)) settings.UsedVehicles.Import(File.ReadAllText(usedAltPath));

            // 9. Coaches DLC (Bus Economy & Bus XP)
            string busEcoPath = Path.Combine(tempFolder, "def", "bus_economy_data.sii");
            if (File.Exists(busEcoPath)) settings.Coaches.ImportBusEconomy(File.ReadAllText(busEcoPath));

            string busXpPath = Path.Combine(tempFolder, "def", "bus_economy_data_xp.sii");
            if (File.Exists(busXpPath)) settings.Coaches.ImportBusXp(File.ReadAllText(busXpPath));

            // 10. Ferries & Trains (Fallback for external mods without ETS2EE_META_V1)
            if (!hasMetaV1)
            {
                string ferryConnDir = Path.Combine(tempFolder, "def", "ferry", "connection");
                if (Directory.Exists(ferryConnDir))
                {
                    var vanillaById = FerryScannerService.LoadVanillaConnections()
                        .ToDictionary(v => v.Id, StringComparer.OrdinalIgnoreCase);

                    foreach (string file in Directory.GetFiles(ferryConnDir, "*.*", SearchOption.AllDirectories)
                        .Where(f => f.EndsWith(".sii", StringComparison.OrdinalIgnoreCase)
                                 || f.EndsWith(".sui", StringComparison.OrdinalIgnoreCase)))
                    {
                        string rawText = File.ReadAllText(file, Encoding.UTF8);
                        string relPath = Path.GetRelativePath(tempFolder, file).Replace('\\', '/');
                        foreach (var parsed in FerryScannerService.ParseConnectionsFromText(rawText, relPath, Path.GetFileName(filePath)))
                        {
                            if (vanillaById.TryGetValue(parsed.Id, out var vanilla))
                            {
                                int? priceOv = parsed.VanillaPrice != vanilla.VanillaPrice ? parsed.VanillaPrice : null;
                                int? timeOv = parsed.VanillaTime != vanilla.VanillaTime ? parsed.VanillaTime : null;
                                if (priceOv.HasValue || timeOv.HasValue)
                                {
                                    settings.Ferries.Overrides[parsed.Id] = new FerryOverride
                                    {
                                        Price = priceOv,
                                        Time = timeOv
                                    };
                                }
                            }
                            else
                            {
                                settings.Ferries.Overrides[parsed.Id] = new FerryOverride
                                {
                                    Price = parsed.VanillaPrice,
                                    Time = parsed.VanillaTime
                                };
                            }
                        }
                    }
                }
            }

            Directory.Delete(tempFolder, true);
            return settings;
        }

        public void ExportMod(ModSettings settings, string workDir, string targetScs, ModMetadata? meta = null)
        {
            if (meta == null) meta = new ModMetadata();

            if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
            if (File.Exists(targetScs)) File.Delete(targetScs);

            string defDir = Path.Combine(workDir, "def");
            Directory.CreateDirectory(defDir);

            // --- 1. Create manifest & mod description ---
            CreateManifest(workDir, meta, settings);

            // --- 2. Process .sii files from embedded templates ---
            ExportEmbeddedFile(defDir, "bank_data.sii", settings.Bank.Export);
            ExportEmbeddedFile(defDir, "damage_data.sii", settings.Damage.Export);
            ExportEmbeddedFile(defDir, "economy_data.sii", settings.Economy.Export);
            ExportEmbeddedFile(defDir, "police_data.sii", settings.Police.Export);
            ExportEmbeddedFile(defDir, "service_data.sii", settings.Service.Export);
            ExportEmbeddedFile(defDir, "skill_data.sii", (ref string content) =>
            {
                settings.Skills.Export(ref content);
                settings.Coaches.ExportBusSkills(ref content);
            });
            ExportEmbeddedFile(defDir, "special_event_data.sii", settings.SpecialEvents.Export);
            ExportEmbeddedFile(defDir, "used_vehicle_config.sii", settings.UsedVehicles.Export);

            // 9. Coaches DLC (mandatory export for ETS2 >= 1.62)
            ExportEmbeddedFile(defDir, "bus_economy_data.sii", settings.Coaches.ExportBusEconomy);
            ExportEmbeddedFile(defDir, "bus_economy_data_xp.sii", settings.Coaches.ExportBusXp);

            // 10. Ferries & Trains (selective cloning of changed/overridden connections)
            ExportFerries(workDir, settings.Ferries);

            // Package as uncompressed .scs archive
            ZipFile.CreateFromDirectory(workDir, targetScs, CompressionLevel.NoCompression, false);
            Directory.Delete(workDir, true);
        }

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private void ExportEmbeddedFile(string defDir, string fileName, ActionRef<string> exportAction)
        {
            string content = ReadResourceText($"Templates.{fileName}");
            if (!string.IsNullOrEmpty(content))
            {
                exportAction(ref content);

                // Replace decimal commas with dots
                content = Regex.Replace(content, @"(?<=\d),(?=\d)", ".");

                File.WriteAllText(Path.Combine(defDir, fileName), content, Utf8NoBom);
            }
        }

        private static void ExportFerries(string workDir, FerrySettings ferries)
        {
            if (!ferries.HasChanges) return;

            IReadOnlyList<FerryConnectionItem> candidateConnections = ferries.Connections;
            if (candidateConnections.Count == 0)
            {
                var fallbackSettings = new FerrySettings();
                fallbackSettings.ApplyScanResult(new FerryScanResult
                {
                    Connections = FerryScannerService.LoadVanillaConnections()
                });
                fallbackSettings.CopyStateFrom(ferries);
                candidateConnections = fallbackSettings.Connections;
            }

            // KRITISCH für ProMods-/Map-Mod-Kompatibilität:
            // Ausschließlich Verbindungen exportieren, die durch globale Multiplikatoren
            // oder individuelle Overrides TATSÄCHLICH veränderte Werte besitzen!
            var routesToExport = candidateConnections.Where(c => c.HasEffectiveChange).ToList();
            if (routesToExport.Count == 0) return;

            foreach (var group in routesToExport.GroupBy(c => c.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                string normRelPath = group.Key.Replace('\\', '/').TrimStart('/');
                if (normRelPath.Contains("..", StringComparison.Ordinal) ||
                    !normRelPath.StartsWith("def/ferry/connection/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string patchedContent = group.First().RawContent;
                if (string.IsNullOrEmpty(patchedContent)) continue;

                foreach (var conn in group)
                {
                    patchedContent = PatchFerryConnectionBlock(patchedContent, conn);
                }

                string fullTargetPath = Path.Combine(workDir, normRelPath.Replace('/', Path.DirectorySeparatorChar));
                string? targetDir = Path.GetDirectoryName(fullTargetPath);
                if (!string.IsNullOrEmpty(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }
                File.WriteAllText(fullTargetPath, patchedContent, Utf8NoBom);
            }
        }

        private static string PatchFerryConnectionBlock(string content, FerryConnectionItem conn)
        {
            string escapedId = Regex.Escape(conn.Id);
            Regex blockRegex = new Regex($@"(?m)(?<header>^[ \t]*ferry_connection[ \t]*:[ \t]*{escapedId}(?![a-zA-Z0-9_.])\s*\{{)(?<body>[^}}]*)\}}");
            return blockRegex.Replace(content, match =>
            {
                string header = match.Groups["header"].Value;
                string body = match.Groups["body"].Value;

                body = Regex.Replace(body, @"(?m)(^[ \t]*price[ \t]*:[ \t]*)[0-9]+", $"${{1}}{conn.EffectivePrice}");
                if (conn.EffectivePriceBus.HasValue)
                {
                    body = Regex.Replace(body, @"(?m)(^[ \t]*price_bus[ \t]*:[ \t]*)[0-9]+", $"${{1}}{conn.EffectivePriceBus.Value}");
                }
                body = Regex.Replace(body, @"(?m)(^[ \t]*time[ \t]*:[ \t]*)[0-9]+", $"${{1}}{conn.EffectiveTime}");

                return header + body + "}";
            }, 1);
        }

        private void CreateManifest(string rootDir, ModMetadata meta, ModSettings settings)
        {
            // --- Bilingual mod description (German & English) ---
            string formattedDescription =
$@"=========================================
{meta.PackageName}
Konfiguriert von / Configured by: {meta.Author}
Tool: ETS2 Economy Equalizer by refskegg
=========================================

[ DEUTSCH - ÜBERSICHT ]
Dieses Mod-Paket passt die interne Spielwirtschaft (ETS2 1.62+) für ein
ausgewogenes und individuelles Spielerlebnis an.
Generiert mit dem ETS2 Economy Equalizer by refskegg.

[ ANGEPASSTE BEREICHE ]
• Kredite & Bankzinsen: Angepasste Limits, Laufzeiten und Raten
• Frachtvergütungen: Skalierte Einnahmen und Entfernungsboni
• Betriebskosten: Treibstoffkosten, Werkstatt- und Abschlepptarife
• Polizei & Bußgelder: Modifizierte Strafen und Toleranzen
• Fähigkeiten (LKW & Bus): Individuelle XP-Raten und Freischaltungen
• Gebrauchtwagenmarkt: Angepasste Angebote, Preise und Verschleiß
• Coaches DLC (Bus Economy): Bus-Linien, Fahrgast-Zufriedenheit, Bus-XP & Bus-Skills
• Fähren & Züge: Optional angepasste Überfahrtspreise und Fahrzeiten

-----------------------------------------

[ ENGLISH - OVERVIEW ]
This mod package customizes the internal game economy (ETS2 1.62+) for a
balanced and personalized driving experience.
Generated with ETS2 Economy Equalizer by refskegg.

[ CUSTOMIZED AREAS ]
• Loans & Bank Interest: Adjusted limits, durations and rates
• Freight Revenue: Scaled payouts and distance bonuses
• Operating Costs: Fuel discounts, service & towing rates
• Police & Fines: Modified penalties, delays and probabilities
• Driver Skills (Truck & Bus): Custom XP rates, payouts and unlocks
• Used Truck Market: Adjusted offers, pricing and wear factors
• Coaches DLC (Bus Economy): Bus lines, passenger satisfaction, bus XP & bus skills
• Ferries & Trains: Optionally customized crossing prices and travel times

-----------------------------------------
Powered by ETS2 Economy Equalizer
Developed by refskegg
=========================================";

            File.WriteAllText(Path.Combine(rootDir, "mod_description.txt"), formattedDescription, Utf8NoBom);

            string manifestContent =
$@"SiiNunit
{{
mod_package : .package_name
{{
    package_version: ""{meta.Version}""
    author: ""{meta.Author} (Tool by refskegg)""
    category[]: ""{meta.Category}""
    icon: ""mod_icon.jpg""
    description_file: ""mod_description.txt""
    display_name: ""{meta.PackageName}""
}}
}}";

            var cleanOverrides = settings.Ferries.Overrides
                .Where(kvp => kvp.Value != null && (kvp.Value.Price.HasValue || kvp.Value.Time.HasValue))
                .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);

            if (settings.Ferries.GlobalPricePercent != 0 || settings.Ferries.GlobalTimePercent != 0 || cleanOverrides.Count > 0)
            {
                var metaDto = new ManifestMetaV1
                {
                    Ferries = new FerrySettings
                    {
                        GlobalPricePercent = settings.Ferries.GlobalPricePercent,
                        GlobalTimePercent = settings.Ferries.GlobalTimePercent,
                        Overrides = cleanOverrides
                    }
                };
                string metaJson = JsonSerializer.Serialize(metaDto, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                });

                const int maxChunkLen = 2000;
                if (metaJson.Length <= maxChunkLen)
                {
                    manifestContent += $"\n# ETS2EE_META_V1: {metaJson}";
                }
                else
                {
                    manifestContent += $"\n# ETS2EE_META_V1: {metaJson.Substring(0, maxChunkLen)}";
                    for (int offset = maxChunkLen; offset < metaJson.Length; offset += maxChunkLen)
                    {
                        int len = Math.Min(maxChunkLen, metaJson.Length - offset);
                        manifestContent += $"\n# ETS2EE_META_V1_CONT: {metaJson.Substring(offset, len)}";
                    }
                }
            }

            File.WriteAllText(Path.Combine(rootDir, "manifest.sii"), manifestContent, Utf8NoBom);

            // Copy mod_icon.jpg from embedded resources
            using (Stream? stream = OpenEmbeddedResourceStream("Templates.mod_icon.jpg"))
            {
                if (stream != null)
                {
                    using (FileStream fileStream = File.Create(Path.Combine(rootDir, "mod_icon.jpg")))
                    {
                        stream.CopyTo(fileStream);
                    }
                }
            }
        }

        // --- Load embedded JSON preset ---
        public ModSettings LoadEmbeddedPreset(string presetFileName)
        {
            string json = ReadResourceText($"Presets.{presetFileName}");
            if (string.IsNullOrWhiteSpace(json))
                return new ModSettings();

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                NumberHandling = JsonNumberHandling.AllowReadingFromString
            };

            return JsonSerializer.Deserialize<ModSettings>(json, options) ?? new ModSettings();
        }

        // --- Helper function: Read text file from embedded resource ---
        private string ReadResourceText(string relativeResourcePath)
        {
            using (Stream? stream = OpenEmbeddedResourceStream(relativeResourcePath))
            {
                if (stream == null) return string.Empty;
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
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

        public delegate void ActionRef<T>(ref T item);

        private sealed class ManifestMetaV1
        {
            public FerrySettings? Ferries { get; set; }
        }
    }
}