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

    public sealed class FerryScanResult
    {
        public List<FerryTemplateDto> Connections { get; init; } = new();
        public int VanillaCount { get; init; }
        public int ModRouteCount { get; init; }
        public int SkippedArchivesCount { get; init; }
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
            From = FerryScannerService.SanitizePortName(dto.From);
            To = FerryScannerService.SanitizePortName(dto.To);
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
        public bool IsModSource => !string.Equals(Source, "Vanilla", StringComparison.OrdinalIgnoreCase);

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
        public int LastVanillaCount { get; set; }

        [JsonIgnore]
        public int LastModRouteCount { get; set; }

        [JsonIgnore]
        public int LastSkippedArchivesCount { get; set; }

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

        public void ResetToDefault()
        {
            GlobalPricePercent = 0;
            GlobalTimePercent = 0;
            Overrides.Clear();

            foreach (var conn in Connections)
            {
                conn.SetOverridesSilently(null, null);
                conn.ApplyGlobalPercentages(0, 0);
            }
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
