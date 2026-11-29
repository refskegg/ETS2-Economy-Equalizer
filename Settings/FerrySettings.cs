using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ETS2_ModTool
{
    public class FerryOverride
    {
        public int? Price { get; set; }
        public int? Time { get; set; }
    }

    public class FerryTemplateDto
    {
        public string Id { get; set; } = string.Empty;
        public string RelativePath { get; set; } = string.Empty;
        public string From { get; set; } = string.Empty;
        public string To { get; set; } = string.Empty;
        public string FromId { get; set; } = string.Empty;
        public string ToId { get; set; } = string.Empty;
        public string Type { get; set; } = "ferry";
        public int VanillaPrice { get; set; }
        public int? VanillaPriceBus { get; set; }
        public int VanillaTime { get; set; }
        public int VanillaDistance { get; set; }
        public string Source { get; set; } = "Vanilla";
        public string RawContent { get; set; } = string.Empty;
    }

    public sealed record SkippedArchiveInfo(string FileName, string ReasonDe, string ReasonEn);

    public sealed class FerryScanResult
    {
        public List<FerryTemplateDto> Connections { get; init; } = new();
        public int VanillaCount { get; init; }
        public int ModRouteCount { get; init; }
        public int SkippedArchivesCount { get; init; }
        public int EncryptedArchivesCount { get; init; }
        public int HashFsArchivesReadCount { get; init; }
        public int GameArchivesReadCount { get; init; }
        public List<SkippedArchiveInfo> SkippedArchives { get; init; } = new();
    }

    public class FerryConnectionItem : INotifyPropertyChanged
    {
        private readonly FerrySettings _parent;
        private int _globalPricePercent;
        private int _globalTimePercent;
        private int? _priceOverride;
        private int? _timeOverride;

        public string Id { get; }
        public string RelativePath { get; }
        public string From { get; }
        public string To { get; }
        public string FromId { get; }
        public string ToId { get; }
        public string Type { get; }
        public string Source { get; }
        public int VanillaPrice { get; }
        public int? VanillaPriceBus { get; }
        public int VanillaTime { get; }
        public int VanillaDistance { get; }
        public string RawContent { get; }

        public FerryConnectionItem(FerrySettings parent, FerryTemplateDto dto)
        {
            _parent = parent;
            Id = dto.Id;
            RelativePath = dto.RelativePath;
            FromId = dto.FromId;
            ToId = dto.ToId;
            From = FerryScannerService.EnrichPortDisplayName(dto.FromId, dto.From);
            To = FerryScannerService.EnrichPortDisplayName(dto.ToId, dto.To);
            Type = dto.Type;
            Source = dto.Source;
            VanillaPrice = dto.VanillaPrice;
            VanillaPriceBus = dto.VanillaPriceBus;
            VanillaTime = dto.VanillaTime;
            VanillaDistance = dto.VanillaDistance;
            RawContent = dto.RawContent;
            _globalPricePercent = parent.GlobalPricePercent;
            _globalTimePercent = parent.GlobalTimePercent;
        }

        public int? PriceOverride
        {
            get => _priceOverride;
            set
            {
                if (_priceOverride == value) return;
                _priceOverride = value;
                SyncToParentDictionary();
                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectivePrice));
                OnPropertyChanged(nameof(EffectivePriceBus));
                OnPropertyChanged(nameof(IsPriceOverridden));
                OnPropertyChanged(nameof(IsOverridden));
            }
        }

        public int? TimeOverride
        {
            get => _timeOverride;
            set
            {
                if (_timeOverride == value) return;
                _timeOverride = value;
                SyncToParentDictionary();
                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectiveTime));
                OnPropertyChanged(nameof(IsTimeOverridden));
                OnPropertyChanged(nameof(IsOverridden));
            }
        }

        public string RouteDisplay => $"{From} → {To}";

        public string TypeDisplay => string.Equals(Type, "train", StringComparison.OrdinalIgnoreCase)
            ? LocalizationManager.T("🚆 Zug", "🚆 Train")
            : LocalizationManager.T("⛴️ Fähre", "⛴️ Ferry");

        public string VanillaTimeDisplay => FormatMinutes(VanillaTime);

        public int GlobalCalculatedPrice => Math.Max(0, (int)Math.Round(VanillaPrice * (1.0 + _globalPricePercent / 100.0)));
        public int GlobalCalculatedTime => Math.Max(1, (int)Math.Round(VanillaTime * (1.0 + _globalTimePercent / 100.0)));

        public int EffectivePrice
        {
            get => _priceOverride ?? GlobalCalculatedPrice;
            set
            {
                int clamped = Math.Max(0, value);
                if (clamped == GlobalCalculatedPrice && _priceOverride == null)
                    return;
                PriceOverride = clamped;
            }
        }

        public int EffectiveTime
        {
            get => _timeOverride ?? GlobalCalculatedTime;
            set
            {
                int clamped = Math.Max(1, value);
                if (clamped == GlobalCalculatedTime && _timeOverride == null)
                    return;
                TimeOverride = clamped;
            }
        }

        public int? EffectivePriceBus
        {
            get
            {
                if (!VanillaPriceBus.HasValue) return null;
                if (_priceOverride.HasValue)
                {
                    return VanillaPrice > 0
                        ? Math.Max(0, (int)Math.Round(VanillaPriceBus.Value * (_priceOverride.Value / (double)VanillaPrice)))
                        : _priceOverride.Value;
                }
                return Math.Max(0, (int)Math.Round(VanillaPriceBus.Value * (1.0 + _globalPricePercent / 100.0)));
            }
        }

        public bool IsPriceOverridden => _priceOverride.HasValue;
        public bool IsTimeOverridden => _timeOverride.HasValue;
        public bool IsOverridden => _priceOverride.HasValue || _timeOverride.HasValue;
        public bool IsModSource => !FerrySettings.IsVanillaOrDlcSource(Source);

        public bool HasEffectiveChange =>
            EffectivePrice != VanillaPrice ||
            EffectiveTime != VanillaTime ||
            EffectivePriceBus != VanillaPriceBus;

        public void ApplyGlobalPercentages(int pricePercent, int timePercent)
        {
            _globalPricePercent = pricePercent;
            _globalTimePercent = timePercent;
            OnPropertyChanged(nameof(GlobalCalculatedPrice));
            OnPropertyChanged(nameof(GlobalCalculatedTime));
            OnPropertyChanged(nameof(EffectivePrice));
            OnPropertyChanged(nameof(EffectivePriceBus));
            OnPropertyChanged(nameof(EffectiveTime));
        }

        public void SetOverridesSilently(int? priceOverride, int? timeOverride)
        {
            _priceOverride = priceOverride;
            _timeOverride = timeOverride;
            OnPropertyChanged(nameof(PriceOverride));
            OnPropertyChanged(nameof(TimeOverride));
            OnPropertyChanged(nameof(EffectivePrice));
            OnPropertyChanged(nameof(EffectivePriceBus));
            OnPropertyChanged(nameof(EffectiveTime));
            OnPropertyChanged(nameof(IsPriceOverridden));
            OnPropertyChanged(nameof(IsTimeOverridden));
            OnPropertyChanged(nameof(IsOverridden));
        }

        public void ResetOverride()
        {
            _priceOverride = null;
            _timeOverride = null;
            _parent.Overrides.Remove(Id);
            OnPropertyChanged(nameof(PriceOverride));
            OnPropertyChanged(nameof(TimeOverride));
            OnPropertyChanged(nameof(EffectivePrice));
            OnPropertyChanged(nameof(EffectivePriceBus));
            OnPropertyChanged(nameof(EffectiveTime));
            OnPropertyChanged(nameof(IsPriceOverridden));
            OnPropertyChanged(nameof(IsTimeOverridden));
            OnPropertyChanged(nameof(IsOverridden));
        }

        public void RefreshLanguage()
        {
            OnPropertyChanged(nameof(TypeDisplay));
        }

        private void SyncToParentDictionary()
        {
            if (_priceOverride.HasValue || _timeOverride.HasValue)
            {
                _parent.Overrides[Id] = new FerryOverride
                {
                    Price = _priceOverride,
                    Time = _timeOverride
                };
            }
            else
            {
                _parent.Overrides.Remove(Id);
            }
        }

        private static string FormatMinutes(int totalMinutes)
        {
            if (totalMinutes < 60) return $"{totalMinutes} min";
            int hours = totalMinutes / 60;
            int mins = totalMinutes % 60;
            return $"{totalMinutes} min ({hours}h {mins:D2}m)";
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public enum FerryQuickPreset
    {
        None = 0,
        Vanilla = 1,
        Cheap = 2,
        Fast = 3,
        Realism = 4,
        HgvReal = 5
    }

    public class FerrySettings
    {
        public int GlobalPricePercent { get; set; } = 0;
        public int GlobalTimePercent { get; set; } = 0;
        public Dictionary<string, FerryOverride> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonIgnore]
        public ObservableCollection<FerryConnectionItem> Connections { get; } = new();

        [JsonIgnore]
        public string ModFolderPath { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Euro Truck Simulator 2",
            "mod");

        [JsonIgnore]
        public string GameFolderPath { get; set; } = FerryScannerService.TryDetectEts2GameFolder();

        [JsonIgnore]
        public int LastVanillaCount { get; set; }

        [JsonIgnore]
        public int LastModRouteCount { get; set; }

        [JsonIgnore]
        public int LastSkippedArchivesCount { get; set; }

        [JsonIgnore]
        public int LastEncryptedArchivesCount { get; set; }

        [JsonIgnore]
        public int LastHashFsArchivesReadCount { get; set; }

        [JsonIgnore]
        public int LastGameArchivesReadCount { get; set; }

        [JsonIgnore]
        public List<SkippedArchiveInfo> SkippedArchives { get; set; } = new();

        public static bool IsVanillaOrDlcSource(string? source) =>
            string.IsNullOrWhiteSpace(source) ||
            string.Equals(source, "Vanilla", StringComparison.OrdinalIgnoreCase) ||
            source.StartsWith("DLC (", StringComparison.OrdinalIgnoreCase);

        [JsonIgnore]
        public bool HasChanges => GlobalPricePercent != 0 || GlobalTimePercent != 0 || Overrides.Count > 0;

        public void ApplyScanResult(FerryScanResult result)
        {
            if (result == null) return;

            Connections.Clear();
            foreach (var dto in result.Connections)
            {
                Connections.Add(new FerryConnectionItem(this, dto));
            }

            LastVanillaCount = result.VanillaCount;
            LastModRouteCount = result.ModRouteCount;
            LastSkippedArchivesCount = result.SkippedArchivesCount;
            LastEncryptedArchivesCount = result.EncryptedArchivesCount;
            LastHashFsArchivesReadCount = result.HashFsArchivesReadCount;
            LastGameArchivesReadCount = result.GameArchivesReadCount;
            SkippedArchives = result.SkippedArchives != null
                ? new List<SkippedArchiveInfo>(result.SkippedArchives)
                : new List<SkippedArchiveInfo>();

            SyncOverridesToConnections();
            SetGlobalPercentages(GlobalPricePercent, GlobalTimePercent);
        }

        public void SetGlobalPercentages(int pricePercent, int timePercent)
        {
            GlobalPricePercent = Math.Clamp(pricePercent, -90, 200);
            GlobalTimePercent = Math.Clamp(timePercent, -90, 200);

            foreach (var conn in Connections)
            {
                conn.ApplyGlobalPercentages(GlobalPricePercent, GlobalTimePercent);
            }
        }

        public void SyncOverridesToConnections()
        {
            foreach (var conn in Connections)
            {
                if (Overrides.TryGetValue(conn.Id, out FerryOverride? ov) && ov != null)
                {
                    conn.SetOverridesSilently(ov.Price, ov.Time);
                }
                else
                {
                    conn.SetOverridesSilently(null, null);
                }
            }
        }

        public void ApplyGlobalPreset(int pricePercent, int timePercent)
        {
            GlobalPricePercent = Math.Clamp(pricePercent, -90, 200);
            GlobalTimePercent = Math.Clamp(timePercent, -90, 200);
            Overrides.Clear();

            foreach (var conn in Connections)
            {
                conn.SetOverridesSilently(null, null);
                conn.ApplyGlobalPercentages(GlobalPricePercent, GlobalTimePercent);
            }
        }

        public void ResetToDefault() => ApplyGlobalPreset(0, 0);

        public (int UpdatedCount, int CuratedCount, int FormulaCount) ApplyRealisticHgvPrices()
        {
            // Global-Preis-Regler auf 0 % zurücksetzen; bestehende GlobalTimePercent & TimeOverrides bleiben erhalten!
            GlobalPricePercent = 0;

            int updated = 0;
            int curated = 0;
            int formula = 0;

            foreach (var conn in Connections)
            {
                conn.ApplyGlobalPercentages(0, GlobalTimePercent);
                var calc = RealisticFerryPricingService.CalculateHgvPrice(conn);

                if (calc.Price != conn.VanillaPrice)
                {
                    conn.PriceOverride = calc.Price;
                    updated++;
                    if (calc.IsCuratedRoute) curated++;
                    else formula++;
                }
                else
                {
                    // Preis entspricht Vanilla (z. B. kostenlose 0-€-Mod-Fähre) -> kein unnötiger Override
                    conn.PriceOverride = null;
                }
            }

            return (updated, curated, formula);
        }

        public FerryQuickPreset DetectActiveQuickPreset()
        {
            // 1. Globale Schnell-Presets sind exakt dann aktiv, wenn keine Einzel-Overrides vorliegen
            //    und GlobalPricePercent / GlobalTimePercent exakt dem jeweiligen Preset entsprechen.
            if (Overrides.Count == 0)
            {
                if (GlobalPricePercent == 0 && GlobalTimePercent == 0)
                    return FerryQuickPreset.Vanilla;
                if (GlobalPricePercent == -60 && GlobalTimePercent == 0)
                    return FerryQuickPreset.Cheap;
                if (GlobalPricePercent == 0 && GlobalTimePercent == -75)
                    return FerryQuickPreset.Fast;
                if (GlobalPricePercent == 40 && GlobalTimePercent == 25)
                    return FerryQuickPreset.Realism;
                return FerryQuickPreset.None;
            }

            // 2. HGV-Preset: GlobalPricePercent == 0 und alle geladenen Routen entsprechen
            //    exakt dem 2-Stufen-HGV-Tarif (mindestens eine Route per PriceOverride angepasst).
            //    Bestehende Zeit-Einstellungen (GlobalTimePercent / TimeOverrides) bleiben frei.
            if (GlobalPricePercent == 0 && Connections.Count > 0)
            {
                bool anyPriceOverride = false;
                foreach (var conn in Connections)
                {
                    int expectedPrice = RealisticFerryPricingService.CalculateHgvPrice(conn).Price;
                    if (expectedPrice != conn.VanillaPrice)
                    {
                        if (conn.PriceOverride != expectedPrice)
                            return FerryQuickPreset.None;
                        anyPriceOverride = true;
                    }
                    else
                    {
                        if (conn.PriceOverride.HasValue)
                            return FerryQuickPreset.None;
                    }
                }

                if (anyPriceOverride)
                    return FerryQuickPreset.HgvReal;
            }

            return FerryQuickPreset.None;
        }

        public void CopyStateFrom(FerrySettings source)
        {
            if (source == null) return;

            GlobalPricePercent = Math.Clamp(source.GlobalPricePercent, -90, 200);
            GlobalTimePercent = Math.Clamp(source.GlobalTimePercent, -90, 200);

            Overrides.Clear();
            if (source.Overrides != null)
            {
                foreach (var kvp in source.Overrides)
                {
                    if (kvp.Value != null && (kvp.Value.Price.HasValue || kvp.Value.Time.HasValue))
                    {
                        Overrides[kvp.Key] = new FerryOverride
                        {
                            Price = kvp.Value.Price,
                            Time = kvp.Value.Time
                        };
                    }
                }
            }

            SyncOverridesToConnections();
            foreach (var conn in Connections)
            {
                conn.ApplyGlobalPercentages(GlobalPricePercent, GlobalTimePercent);
            }
        }
    }
}
