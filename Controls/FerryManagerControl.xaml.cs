using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;

namespace ETS2_ModTool.Controls
{
    public partial class FerryManagerControl : UserControl
    {
        private sealed record SourceFilterOption(string Key, string DisplayName);
        private const string SourceKeyAll = "__ALL__";
        private const string SourceKeyVanilla = "__VANILLA__";

        private FerrySettings? _settings;
        private ICollectionView? _view;
        private bool _isSyncingControls;

        public event Action? OnFerrySettingsModified;
        public event Action<string>? OnStatusMessage;

        public FerryManagerControl()
        {
            InitializeComponent();
            PopulateSourceFilterCombo();
            PopulateFilterCombo();
            ApplyLanguage();
        }

        public void BindSettings(FerrySettings settings)
        {
            _settings = settings;
            RefreshFromModel();
        }

        public void RefreshFromModel()
        {
            if (_settings == null) return;

            _isSyncingControls = true;
            try
            {
                txtModFolderPath.Text = _settings.ModFolderPath;
                txtGameFolderPath.Text = _settings.GameFolderPath;
                sldGlobalPrice.Value = _settings.GlobalPricePercent;
                sldGlobalTime.Value = _settings.GlobalTimePercent;
                txtGlobalPrice.Text = _settings.GlobalPricePercent.ToString(CultureInfo.InvariantCulture);
                txtGlobalTime.Text = _settings.GlobalTimePercent.ToString(CultureInfo.InvariantCulture);
                UpdateFactorLabels();

                PopulateSourceFilterCombo();

                _view = CollectionViewSource.GetDefaultView(_settings.Connections);
                if (_view != null)
                {
                    _view.Filter = FilterConnection;
                    _view.Refresh();
                    dgFerries.ItemsSource = _view;
                }

                UpdateCountersAndBadges();
                UpdateQuickPresetVisualStates();
            }
            finally
            {
                _isSyncingControls = false;
            }
        }

        public void ApplyLanguage()
        {
            txtHelpHeader.Text = LocalizationManager.T(
                "Hilfe, Funktionsweise & wichtige Hinweise zur Mod-Ladereihenfolge (Load Order)",
                "Help, How It Works & Important Mod Load Order Notes");
            txtHelpHowItWorksTitle.Text = LocalizationManager.T(
                "⚙️ Funktionsweise",
                "⚙️ How It Works");
            txtHelpHowItWorks1.Text = LocalizationManager.T(
                "• Globale Multiplikatoren & Schnell-Presets: Die Regler skalieren Fähr-/Zugpreise und Überfahrtszeiten global von -90 % bis +200 % (Faktor ×0,10 bis ×3,00). Schnell-Presets setzen beide Regler bequem mit einem Klick. „🚛 Reale Frachtpreise (HGV)“ rechnet alle geladenen Vanilla-, DLC- und Mod-Routen dynamisch auf realistische LKW-Speditionstarife als editierbare Einzel-Overrides um. Ein Wechsel zurück auf ein globales Schnell-Preset setzt bestehende Einzel-Overrides automatisch zurück.",
                "• Global Multipliers & Quick Presets: The sliders scale ferry/train prices and crossing times globally from -90% to +200% (factor ×0.10 to ×3.00). Quick Presets apply common combinations with one click. \"🚛 Real Freight Prices (HGV)\" dynamically converts all loaded Vanilla, DLC and mod routes into realistic truck freight tariffs as editable per-route overrides. Switching back to a global Quick Preset automatically clears existing per-route overrides.");
            txtHelpHowItWorks2.Text = LocalizationManager.T(
                "• Individuelle Tabellen-Overrides: Ein direkter Wert in „Neuer Preis (€)“ oder „Neue Zeit (min)“ entkoppelt diese Route vom Global-Regler (gold markiert). Für kostenlose Überfahrten einfach 0 € eintragen; die kürzestmögliche Überfahrtszeit beträgt 1 min (ETS2-Sicherheitsminimum).",
                "• Individual Table Overrides: Typing a custom value in \"New Price (€)\" or \"New Time (min)\" decouples that route from the global sliders (highlighted in amber). Enter 0 € for free crossings; the shortest supported crossing time is 1 min (ETS2 safety minimum).");
            txtHelpHowItWorks3.Text = LocalizationManager.T(
                "• Selektiver .scs-Export (Map-Mod-Schutz): Beim Export werden ausschließlich Routen in die .scs-Mod geschrieben, deren Preis oder Zeit tatsächlich vom Ursprungswert abweicht. Unveränderte Vanilla- und Map-Mod-Verbindungen bleiben komplett unangetastet.",
                "• Selective .scs Export (Map Mod Protection): Only routes whose effective price or time actually differs from their original value are written into the .scs archive. Unchanged Vanilla and map-mod connections remain completely untouched.");
            txtHelpLoadOrderTitle.Text = LocalizationManager.T(
                "⚠️ Wichtiger Hinweis zur Mod-Ladereihenfolge (Load Order)",
                "⚠️ Important Note on Mod Load Order");
            txtHelpLoadOrderBody.Text = LocalizationManager.T(
                "Platziere die erzeugte .scs-Mod im in-game Mod-Manager immer ÜBER (höhere Priorität als) anderen Economy-, Map- und Fähr-Mods (z. B. ProMods, Roextended, RusMap, Ferry Collection usw.). Nur so greifen deine angepassten Fähr- und Zugwerte zuverlässig und werden nicht von Map-Mods überschrieben.",
                "In the in-game Mod Manager, always place the generated .scs mod ABOVE (higher priority than) other economy, map and ferry mods (e.g. ProMods, Roextended, RusMap, Ferry Collection, etc.). This ensures your customized ferry and train values take effect and are not overwritten by map mods.");

            txtScannerTitle.Text = LocalizationManager.T("🔍 Hybrid-Datenquelle (Vanilla + Mod-Scanner)", "🔍 Hybrid Data Source (Vanilla + Mod Scanner)");
            lblModFolder.Text = LocalizationManager.T("Mod-Ordner", "Mod Folder");
            lblGameFolder.Text = LocalizationManager.T("ETS2-Ordner (opt.)", "ETS2 Folder (opt.)");
            btnBrowseModFolder.Content = LocalizationManager.T("📂 Ordner...", "📂 Folder...");
            btnScanMods.Content = LocalizationManager.T("🔄 Mods scannen", "🔄 Scan Mods");
            btnBrowseGameFolder.ToolTip = LocalizationManager.T("ETS2-Installationsordner auswählen (optional für direkte Spiel-/DLC-Scans)", "Select ETS2 installation folder (optional for direct game/DLC scanning)");
            btnClearGameFolder.ToolTip = LocalizationManager.T("ETS2-Spieleordner deaktivieren und auf eingebettete Vanilla-Daten zurückfallen", "Disable ETS2 game folder and fall back to embedded Vanilla data");
            txtReadOnlyHint.Text = LocalizationManager.T(
                "ZIP- und unverschlüsselte HashFS-v1/v2-Archive (SCS#) werden strikt lesend (Read-Only) geöffnet; verschlüsselte Archive werden sicher übersprungen.",
                "ZIP and unencrypted HashFS v1/v2 archives (SCS#) are opened strictly Read-Only; encrypted archives are safely skipped.");

            txtGlobalTitle.Text = LocalizationManager.T("⚙️ Globale Preis- & Zeit-Steuerung", "⚙️ Global Price & Time Control");
            btnResetAllFerries.Content = LocalizationManager.T("↺ Standard", "↺ Default");
            btnQuickVanilla.Content = LocalizationManager.T("⚙️ Vanilla (0 % / 0 %)", "⚙️ Vanilla (0% / 0%)");
            btnQuickCheap.Content = LocalizationManager.T("💸 Günstig / Flatrate (-60 % / 0 %)", "💸 Budget / Flat (-60% / 0%)");
            btnQuickFast.Content = LocalizationManager.T("⚡ Fast-Travel (0 % / -75 %)", "⚡ Fast-Travel (0% / -75%)");
            btnQuickRealism.Content = LocalizationManager.T("🛳️ Realismus-Tickets (+40 % / +25 %)", "🛳️ Realism Tickets (+40% / +25%)");
            btnQuickHgvReal.Content = LocalizationManager.T("🚛 Reale Frachtpreise (HGV)", "🚛 Real Freight Prices (HGV)");
            btnQuickHgvReal.ToolTip = LocalizationManager.T(
                "Berechnet realistische Speditionstarife für 16,5-m-Sattelzüge (Stufe 1: kuratierte Hauptrouten, Stufe 2: degressive Zeit-Formel für alle übrigen & Mod-Fähren) direkt als editierbare Einzel-Overrides. Zeit-Einstellungen bleiben erhalten.",
                "Calculates realistic 16.5m HGV freight tariffs (Tier 1: curated major routes, Tier 2: degressive time formula for all other & mod ferries) directly as editable per-route overrides. Crossing time settings remain unchanged.");
            lblGlobalPrice.Text = LocalizationManager.T("Fähr- & Zugpreise (%)", "Ferry & Train Prices (%)");
            lblGlobalTime.Text = LocalizationManager.T("Überfahrtszeit (%)", "Crossing Time (%)");

            txtTableTitle.Text = LocalizationManager.T("⛴️ Einzelverbindungen & Overrides", "⛴️ Individual Connections & Overrides");
            btnClearAllOverrides.Content = LocalizationManager.T("↺ Alle Overrides löschen", "↺ Clear All Overrides");

            colType.Header = LocalizationManager.T("Typ", "Type");
            colRoute.Header = LocalizationManager.T("Route", "Route");
            colSource.Header = LocalizationManager.T("Quelle", "Source");
            colDistance.Header = LocalizationManager.T("Distanz", "Distance");
            colBasePrice.Header = LocalizationManager.T("Basis-Preis", "Base Price");
            colNewPrice.Header = LocalizationManager.T("Neuer Preis (€)", "New Price (€)");
            colBaseTime.Header = LocalizationManager.T("Basis-Zeit", "Base Time");
            colNewTime.Header = LocalizationManager.T("Neue Zeit (min)", "New Time (min)");
            colReset.Header = LocalizationManager.T("Reset", "Reset");

            txtFerrySearchPlaceholder.Text = LocalizationManager.T(
                "Route, Hafen oder Mod suchen...",
                "Search route, port or mod...");

            PopulateSourceFilterCombo();

            bool prevSync = _isSyncingControls;
            _isSyncingControls = true;
            try
            {
                int selectedFilterIdx = cmbFerryFilter.SelectedIndex;
                PopulateFilterCombo();
                cmbFerryFilter.SelectedIndex = selectedFilterIdx >= 0 ? selectedFilterIdx : 0;
            }
            finally
            {
                _isSyncingControls = prevSync;
            }

            if (_settings != null)
            {
                foreach (var conn in _settings.Connections)
                    conn.RefreshLanguage();
                _view?.Refresh();
                UpdateCountersAndBadges();
                UpdateQuickPresetVisualStates();
            }
        }

        private void PopulateSourceFilterCombo()
        {
            string previousKey = (cmbSourceFilter.SelectedItem as SourceFilterOption)?.Key ?? SourceKeyAll;

            var options = new List<SourceFilterOption>
            {
                new(SourceKeyAll, LocalizationManager.T("Alle Quellen", "All Sources")),
                new(SourceKeyVanilla, "Vanilla / DLC")
            };

            if (_settings != null)
            {
                var modSources = _settings.Connections
                    .Where(c => c.IsModSource && !string.IsNullOrWhiteSpace(c.Source))
                    .Select(c => c.Source.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

                foreach (string modSource in modSources)
                {
                    options.Add(new SourceFilterOption(modSource, modSource));
                }
            }

            bool prevSync = _isSyncingControls;
            _isSyncingControls = true;
            try
            {
                cmbSourceFilter.ItemsSource = options;
                int matchIdx = options.FindIndex(o => string.Equals(o.Key, previousKey, StringComparison.OrdinalIgnoreCase));
                cmbSourceFilter.SelectedIndex = matchIdx >= 0 ? matchIdx : 0;
            }
            finally
            {
                _isSyncingControls = prevSync;
            }
        }

        private void PopulateFilterCombo()
        {
            cmbFerryFilter.Items.Clear();
            cmbFerryFilter.Items.Add(LocalizationManager.T("Alle", "All"));
            cmbFerryFilter.Items.Add(LocalizationManager.T("Nur Fähren", "Ferries Only"));
            cmbFerryFilter.Items.Add(LocalizationManager.T("Nur Züge", "Trains Only"));
            cmbFerryFilter.Items.Add(LocalizationManager.T("Nur Einzel-Overrides", "Overrides Only"));
            if (cmbFerryFilter.SelectedIndex < 0) cmbFerryFilter.SelectedIndex = 0;
        }

        private bool FilterConnection(object obj)
        {
            if (obj is not FerryConnectionItem item) return false;

            // 1. Typ- / Override-Filter
            int filterIdx = cmbFerryFilter?.SelectedIndex ?? 0;
            if (filterIdx == 1 && !string.Equals(item.Type, "ferry", StringComparison.OrdinalIgnoreCase)) return false;
            if (filterIdx == 2 && !string.Equals(item.Type, "train", StringComparison.OrdinalIgnoreCase)) return false;
            if (filterIdx == 3 && !item.IsOverridden) return false;

            // 2. Quellen-Filter
            if (cmbSourceFilter?.SelectedItem is SourceFilterOption selectedSource)
            {
                if (selectedSource.Key == SourceKeyVanilla && item.IsModSource)
                    return false;
                if (selectedSource.Key != SourceKeyAll &&
                    selectedSource.Key != SourceKeyVanilla &&
                    !string.Equals(item.Source, selectedSource.Key, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // 3. Suchtext-Filter (null-sicher, inkl. bereinigter Namen & interner Port-IDs)
            string query = (txtFerrySearch?.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(query))
            {
                bool matches =
                    (item.From?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.To?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.RouteDisplay?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.FromId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.ToId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.Id?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.Source?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (item.TypeDisplay?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
                if (!matches) return false;
            }

            return true;
        }

        private void UpdateFactorLabels()
        {
            if (_settings == null) return;
            lblGlobalPriceFactor.Text = FormatPercentFactor(_settings.GlobalPricePercent);
            lblGlobalTimeFactor.Text = FormatPercentFactor(_settings.GlobalTimePercent);
        }

        private static string FormatPercentFactor(int percent)
        {
            string sign = percent > 0 ? "+" : "";
            double factor = 1.0 + percent / 100.0;
            return $"{sign}{percent} % (×{factor:0.00})";
        }

        private void UpdateCountersAndBadges()
        {
            if (_settings == null) return;

            int v = _settings.LastVanillaCount;
            int m = _settings.LastModRouteCount;
            int s = _settings.LastSkippedArchivesCount;
            int e = _settings.LastEncryptedArchivesCount;
            int h = _settings.LastHashFsArchivesReadCount;
            int g = _settings.LastGameArchivesReadCount;

            txtScanBadge.Text = e > 0
                ? LocalizationManager.T(
                    $"{v} Vanilla / DLC • {m} Mod-Routen • {s} verschl./überspr.",
                    $"{v} Vanilla / DLC • {m} Mod Routes • {s} encr./skipped")
                : LocalizationManager.T(
                    $"{v} Vanilla / DLC • {m} Mod-Routen • {s} übersprungen",
                    $"{v} Vanilla / DLC • {m} Mod Routes • {s} skipped");

            string baseTooltip = LocalizationManager.T(
                $"Vanilla/DLC-Routen: {v}\nMod-Routen: {m}\nGelesene Spiel-Archive (HashFS): {g}\nGelesene Mod-Archive (HashFS): {h}\nÜbersprungene / verschlüsselte Archive: {s} (davon verschlüsselt/gesperrt: {e})",
                $"Vanilla/DLC routes: {v}\nMod routes: {m}\nGame archives read (HashFS): {g}\nMod archives read (HashFS): {h}\nSkipped / encrypted archives: {s} (encrypted/locked: {e})");

            if (_settings.SkippedArchives.Count > 0)
            {
                string skippedHeader = LocalizationManager.T("Übersprungene Archive:", "Skipped archives:");
                var lines = _settings.SkippedArchives.Select(a =>
                    $"• {a.FileName} – {LocalizationManager.T(a.ReasonDe, a.ReasonEn)}");
                baseTooltip += $"\n\n{skippedHeader}\n{string.Join("\n", lines)}";
            }

            brdScanBadge.ToolTip = baseTooltip;
            txtScanBadge.ToolTip = null;

            int visibleCount = 0;
            if (_view != null)
            {
                foreach (var _ in _view) visibleCount++;
            }

            txtFilteredCount.Text = LocalizationManager.T(
                $"{visibleCount} von {_settings.Connections.Count} Verbindungen angezeigt",
                $"{visibleCount} of {_settings.Connections.Count} connections shown");

            btnClearAllOverrides.IsEnabled = _settings.Overrides.Count > 0;
        }

        private void brdScanBadge_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_settings == null) return;

            string title = LocalizationManager.T(
                "Scan-Details & übersprungene Archive",
                "Scan Details & Skipped Archives");

            if (_settings.SkippedArchives.Count == 0)
            {
                string emptyMsg = LocalizationManager.T(
                    "Es wurden keine Archive beim letzten Scan übersprungen.",
                    "No archives were skipped during the last scan.");
                MessageBox.Show(emptyMsg, title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string header = LocalizationManager.T(
                $"Folgende {_settings.SkippedArchives.Count} Archive wurden beim Scan übersprungen:",
                $"The following {_settings.SkippedArchives.Count} archives were skipped during the scan:");
            var lines = _settings.SkippedArchives.Select(a =>
                $"• {a.FileName} — {LocalizationManager.T(a.ReasonDe, a.ReasonEn)}");
            string msg = $"{header}\n\n{string.Join("\n", lines)}";

            MessageBox.Show(msg, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ApplyGlobalSliders(int pricePercent, int timePercent, bool notifyModified = true)
        {
            if (_settings == null) return;

            _isSyncingControls = true;
            try
            {
                _settings.SetGlobalPercentages(pricePercent, timePercent);
                sldGlobalPrice.Value = _settings.GlobalPricePercent;
                sldGlobalTime.Value = _settings.GlobalTimePercent;
                txtGlobalPrice.Text = _settings.GlobalPricePercent.ToString(CultureInfo.InvariantCulture);
                txtGlobalTime.Text = _settings.GlobalTimePercent.ToString(CultureInfo.InvariantCulture);
                UpdateFactorLabels();
            }
            finally
            {
                _isSyncingControls = false;
            }

            UpdateQuickPresetVisualStates();
            if (notifyModified) OnFerrySettingsModified?.Invoke();
        }

        public FerryQuickPreset ActiveQuickPreset => _settings?.DetectActiveQuickPreset() ?? FerryQuickPreset.None;

        private void UpdateQuickPresetVisualStates()
        {
            FerryQuickPreset active = ActiveQuickPreset;
            SetPresetButtonActive(btnQuickVanilla, active == FerryQuickPreset.Vanilla);
            SetPresetButtonActive(btnQuickCheap, active == FerryQuickPreset.Cheap);
            SetPresetButtonActive(btnQuickFast, active == FerryQuickPreset.Fast);
            SetPresetButtonActive(btnQuickRealism, active == FerryQuickPreset.Realism);
            SetPresetButtonActive(btnQuickHgvReal, active == FerryQuickPreset.HgvReal);
        }

        private static void SetPresetButtonActive(Button? button, bool isActive)
        {
            if (button == null) return;
            button.Tag = isActive ? "Active" : null;
        }

        private void ApplyQuickGlobalPreset(int pricePercent, int timePercent, string statusDe, string statusEn)
        {
            if (_settings == null) return;

            _isSyncingControls = true;
            try
            {
                _settings.ApplyGlobalPreset(pricePercent, timePercent);
                sldGlobalPrice.Value = _settings.GlobalPricePercent;
                sldGlobalTime.Value = _settings.GlobalTimePercent;
                txtGlobalPrice.Text = _settings.GlobalPricePercent.ToString(CultureInfo.InvariantCulture);
                txtGlobalTime.Text = _settings.GlobalTimePercent.ToString(CultureInfo.InvariantCulture);
                UpdateFactorLabels();
            }
            finally
            {
                _isSyncingControls = false;
            }

            _view?.Refresh();
            UpdateCountersAndBadges();
            UpdateQuickPresetVisualStates();
            OnFerrySettingsModified?.Invoke();
            OnStatusMessage?.Invoke(LocalizationManager.T(statusDe, statusEn));
        }

        private async void btnScanMods_Click(object sender, RoutedEventArgs e)
        {
            if (_settings == null) return;
            _settings.ModFolderPath = txtModFolderPath.Text.Trim();
            _settings.GameFolderPath = txtGameFolderPath.Text.Trim();
            btnScanMods.IsEnabled = false;
            try
            {
                string modPath = _settings.ModFolderPath;
                string gamePath = _settings.GameFolderPath;
                FerryScanResult result = await Task.Run(() => FerryScannerService.ScanAllToResult(modPath, gamePath));
                _settings.ApplyScanResult(result);
                RefreshFromModel();
                OnStatusMessage?.Invoke(LocalizationManager.T(
                    $"Fähren-Scan abgeschlossen: {_settings.LastVanillaCount} Vanilla / DLC, {_settings.LastModRouteCount} Mod-Routen.",
                    $"Ferry scan complete: {_settings.LastVanillaCount} Vanilla / DLC, {_settings.LastModRouteCount} Mod routes."));
            }
            catch (Exception ex)
            {
                OnStatusMessage?.Invoke(LocalizationManager.T(
                    $"Fähren-Scan fehlgeschlagen: {ex.Message}",
                    $"Ferry scan failed: {ex.Message}"));
            }
            finally
            {
                btnScanMods.IsEnabled = true;
            }
        }

        private void btnBrowseGameFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog
            {
                Title = LocalizationManager.T("ETS2-Installationsordner auswählen", "Select ETS2 Installation Folder"),
                InitialDirectory = System.IO.Directory.Exists(txtGameFolderPath.Text) ? txtGameFolderPath.Text : string.Empty
            };

            if (dlg.ShowDialog() == true)
            {
                txtGameFolderPath.Text = dlg.FolderName;
                if (_settings != null) _settings.GameFolderPath = dlg.FolderName;
                btnScanMods_Click(sender, e);
            }
        }

        private void btnClearGameFolder_Click(object sender, RoutedEventArgs e)
        {
            txtGameFolderPath.Text = string.Empty;
            if (_settings != null) _settings.GameFolderPath = string.Empty;
            btnScanMods_Click(sender, e);
        }

        private void btnBrowseModFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog
            {
                Title = LocalizationManager.T("ETS2 Mod-Ordner auswählen", "Select ETS2 Mod Folder"),
                InitialDirectory = System.IO.Directory.Exists(txtModFolderPath.Text) ? txtModFolderPath.Text : string.Empty
            };

            if (dlg.ShowDialog() == true)
            {
                txtModFolderPath.Text = dlg.FolderName;
                if (_settings != null) _settings.ModFolderPath = dlg.FolderName;
                btnScanMods_Click(sender, e);
            }
        }

        private void btnResetAllFerries_Click(object sender, RoutedEventArgs e)
        {
            if (_settings == null) return;
            _settings.ResetToDefault();
            RefreshFromModel();
            _view?.Refresh();
            OnFerrySettingsModified?.Invoke();
            OnStatusMessage?.Invoke(LocalizationManager.T(
                "Fährenmanager auf Standard zurückgesetzt.",
                "Ferry Manager reset to defaults."));
        }

        private void btnQuickVanilla_Click(object sender, RoutedEventArgs e) =>
            ApplyQuickGlobalPreset(
                0, 0,
                "Fähren-Preset „Vanilla (0 % / 0 %)“ angewendet – alle Einzel-Overrides zurückgesetzt.",
                "Ferry preset \"Vanilla (0% / 0%)\" applied – all per-route overrides cleared.");

        private void btnQuickCheap_Click(object sender, RoutedEventArgs e) =>
            ApplyQuickGlobalPreset(
                -60, 0,
                "Fähren-Preset „Günstig / Flatrate (-60 % / 0 %)“ angewendet.",
                "Ferry preset \"Budget / Flat (-60% / 0%)\" applied.");

        private void btnQuickFast_Click(object sender, RoutedEventArgs e) =>
            ApplyQuickGlobalPreset(
                0, -75,
                "Fähren-Preset „Fast-Travel (0 % / -75 %)“ angewendet.",
                "Ferry preset \"Fast-Travel (0% / -75%)\" applied.");

        private void btnQuickRealism_Click(object sender, RoutedEventArgs e) =>
            ApplyQuickGlobalPreset(
                40, 25,
                "Fähren-Preset „Realismus-Tickets (+40 % / +25 %)“ angewendet.",
                "Ferry preset \"Realism Tickets (+40% / +25%)\" applied.");

        private void btnQuickHgvReal_Click(object sender, RoutedEventArgs e)
        {
            if (_settings == null) return;

            var (updated, curated, formula) = _settings.ApplyRealisticHgvPrices();
            RefreshFromModel();
            OnFerrySettingsModified?.Invoke();

            OnStatusMessage?.Invoke(LocalizationManager.T(
                $"Reale Frachtpreise (HGV) angewendet: {updated} Routen aktualisiert ({curated} kuratiert, {formula} per Zeit-Formel) – alle Werte einzeln editierbar.",
                $"Real Freight Prices (HGV) applied: {updated} routes updated ({curated} curated, {formula} via time formula) – all values individually editable."));
        }

        private void btnPriceMinus_Click(object sender, RoutedEventArgs e)
        {
            if (_settings != null) ApplyGlobalSliders(_settings.GlobalPricePercent - 5, _settings.GlobalTimePercent);
        }

        private void btnPricePlus_Click(object sender, RoutedEventArgs e)
        {
            if (_settings != null) ApplyGlobalSliders(_settings.GlobalPricePercent + 5, _settings.GlobalTimePercent);
        }

        private void btnTimeMinus_Click(object sender, RoutedEventArgs e)
        {
            if (_settings != null) ApplyGlobalSliders(_settings.GlobalPricePercent, _settings.GlobalTimePercent - 5);
        }

        private void btnTimePlus_Click(object sender, RoutedEventArgs e)
        {
            if (_settings != null) ApplyGlobalSliders(_settings.GlobalPricePercent, _settings.GlobalTimePercent + 5);
        }

        private void sldGlobalPrice_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isSyncingControls || _settings == null) return;
            ApplyGlobalSliders((int)Math.Round(sldGlobalPrice.Value), _settings.GlobalTimePercent);
        }

        private void sldGlobalTime_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isSyncingControls || _settings == null) return;
            ApplyGlobalSliders(_settings.GlobalPricePercent, (int)Math.Round(sldGlobalTime.Value));
        }

        private void txtGlobalPrice_LostFocus(object sender, RoutedEventArgs e) => CommitPriceTextBox();
        private void txtGlobalTime_LostFocus(object sender, RoutedEventArgs e) => CommitTimeTextBox();

        private void txtGlobalPrice_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) CommitPriceTextBox();
        }

        private void txtGlobalTime_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) CommitTimeTextBox();
        }

        private void CommitPriceTextBox()
        {
            if (_settings == null) return;
            if (int.TryParse(txtGlobalPrice.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                ApplyGlobalSliders(val, _settings.GlobalTimePercent);
            else
                txtGlobalPrice.Text = _settings.GlobalPricePercent.ToString(CultureInfo.InvariantCulture);
        }

        private void CommitTimeTextBox()
        {
            if (_settings == null) return;
            if (int.TryParse(txtGlobalTime.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                ApplyGlobalSliders(_settings.GlobalPricePercent, val);
            else
                txtGlobalTime.Text = _settings.GlobalTimePercent.ToString(CultureInfo.InvariantCulture);
        }

        private void txtFerrySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            txtFerrySearchPlaceholder.Visibility = string.IsNullOrWhiteSpace(txtFerrySearch.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            _view?.Refresh();
            UpdateCountersAndBadges();
        }

        private void cmbSourceFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingControls) return;
            _view?.Refresh();
            UpdateCountersAndBadges();
        }

        private void cmbFerryFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncingControls) return;
            _view?.Refresh();
            UpdateCountersAndBadges();
        }

        private void btnClearAllOverrides_Click(object sender, RoutedEventArgs e)
        {
            if (_settings == null) return;
            _settings.Overrides.Clear();
            foreach (var conn in _settings.Connections)
                conn.ResetOverride();

            _view?.Refresh();
            UpdateCountersAndBadges();
            UpdateQuickPresetVisualStates();
            OnFerrySettingsModified?.Invoke();
        }

        private void btnRowReset_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is FerryConnectionItem item)
            {
                item.ResetOverride();
                _view?.Refresh();
                UpdateCountersAndBadges();
                UpdateQuickPresetVisualStates();
                OnFerrySettingsModified?.Invoke();
            }
        }

        private void CellTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox tb)
            {
                tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                UpdateCountersAndBadges();
                UpdateQuickPresetVisualStates();
                OnFerrySettingsModified?.Invoke();
                Keyboard.ClearFocus();
            }
        }

        private void CellTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                UpdateCountersAndBadges();
                UpdateQuickPresetVisualStates();
                OnFerrySettingsModified?.Invoke();
            }
        }
    }
}
