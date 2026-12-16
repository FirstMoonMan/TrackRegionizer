using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.WinForms;

namespace TrackRegionizer;

public class MainForm : Form
{
    private static readonly string AppVersion =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.6.0";

    private static readonly string PrefsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TrackRegionizer", "prefs.json");

    // Windows 11 Fluent Light Palette
    private static readonly Color BgCanvas = Color.FromArgb(243, 243, 243);
    private static readonly Color BgCard = Color.White;
    private static readonly Color BorderSubtle = Color.FromArgb(229, 229, 229);
    private static readonly Color TextPrimary = Color.FromArgb(26, 26, 26);
    private static readonly Color TextSecondary = Color.FromArgb(92, 92, 92);

    private AppPreferences _prefs = new();
    private readonly SortableBindingList<AnalysisResult> _results = [];

    // Menu items for live language switching
    private ToolStripMenuItem _miFile = null!, _miOpen = null!, _miSave = null!, _miRename = null!, _miClear = null!, _miExit = null!;
    private ToolStripMenuItem _miView = null!, _miToggleConfig = null!, _miStreet = null!, _miSatellite = null!;
    private ToolStripMenuItem _miLang = null!, _miLangEn = null!, _miLangFr = null!;
    private ToolStripMenuItem _miHelp = null!, _miAbout = null!;

    // Form controls
    private Panel _configCard = null!;
    private SplitContainer _split = null!;
    private Label _lblRegions = null!, _lblCustom = null!, _lblCities = null!, _lblTolerance = null!, _lblMinPop = null!;
    private TextBox _txtRegions = null!, _txtCustom = null!, _txtCities = null!;
    private FluentButton _btnBrowseRegions = null!, _btnBrowseCustom = null!, _btnBrowseCities = null!;
    private FluentButton _btnDlRegions = null!, _btnDlCities = null!, _btnExport = null!, _btnRename = null!;
    private NumericUpDown _numTolerance = null!, _numMinPop = null!;
    private CheckBox _chkPrioritizeCustom = null!;
    private DataGridView _grid = null!;
    private WebView2 _mapView = null!;
    private bool _mapReady;
    private ToolStripStatusLabel _lblStatus = null!;
    private ToolStripProgressBar _progressBar = null!;

    public MainForm()
    {
        LoadPreferences();
        L.SetLanguage(_prefs.Language);

        int maxH = Screen.PrimaryScreen?.WorkingArea.Height ?? 900;

        Text = $"TrackRegionizer v{AppVersion}";
        Size = new Size(1280, Math.Min(900, maxH));
        MinimumSize = new Size(960, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgCanvas;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        AllowDrop = true;

        BuildUi();
        ApplyLanguage();

        Shown += async (_, _) =>
        {
            _split.SplitterDistance = Math.Max(150, _split.Height / 3);
            ConfigureNearbyCitiesFill();
            await InitializeMapAsync();
        };

        DragEnter += HandleDragEnter;
        DragDrop += HandleDragDrop;
        FormClosing += (_, _) => SavePreferences();
    }

    private void HandleDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void HandleDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
            await ProcessFilesAsync(files);
    }

    private void BuildUi()
    {
        // 1. Menu Strip (File / View / Language / Help)
        var menu = new MenuStrip
        {
            BackColor = BgCard,
            Padding = new Padding(6, 3, 6, 3),
            Renderer = new ToolStripProfessionalRenderer(new FluentMenuColors())
        };

        _miFile = new ToolStripMenuItem();
        _miOpen = new ToolStripMenuItem("", null, async (_, _) => await OpenFilesDialogAsync()) { ShortcutKeys = Keys.Control | Keys.O };
        _miSave = new ToolStripMenuItem("", null, (_, _) => SaveCsvDialog()) { ShortcutKeys = Keys.Control | Keys.S };
        _miRename = new ToolStripMenuItem("", null, (_, _) => RenameSelectedFiles()) { ShortcutKeys = Keys.Control | Keys.R };
        _miClear = new ToolStripMenuItem("", null, (_, _) => { _results.Clear(); _ = ClearMapAsync(); });
        _miExit = new ToolStripMenuItem("", null, (_, _) => Close());
        _miFile.DropDownItems.AddRange([_miOpen, _miSave, _miRename, new ToolStripSeparator(), _miClear, new ToolStripSeparator(), _miExit]);

        _miView = new ToolStripMenuItem();
        _miToggleConfig = new ToolStripMenuItem("", null, (s, _) =>
        {
            _configCard.Visible = ((ToolStripMenuItem)s!).Checked;
        }) { Checked = true, CheckOnClick = true };
        _miStreet = new ToolStripMenuItem("", null, async (_, _) => await SetMapLayerAsync("street"));
        _miSatellite = new ToolStripMenuItem("", null, async (_, _) => await SetMapLayerAsync("satellite"));
        _miView.DropDownItems.AddRange([_miToggleConfig, new ToolStripSeparator(), _miStreet, _miSatellite]);

        _miLang = new ToolStripMenuItem();
        _miLangEn = new ToolStripMenuItem("English", null, (_, _) => SwitchLanguage("en"));
        _miLangFr = new ToolStripMenuItem("Français", null, (_, _) => SwitchLanguage("fr"));
        _miLang.DropDownItems.AddRange([_miLangEn, _miLangFr]);

        _miHelp = new ToolStripMenuItem();
        _miAbout = new ToolStripMenuItem("", null, (_, _) =>
            MessageBox.Show(L.F("DlgAboutBody", AppVersion), L.T("DlgAboutTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information));
        _miHelp.DropDownItems.Add(_miAbout);

        menu.Items.AddRange([_miFile, _miView, _miLang, _miHelp]);
        MainMenuStrip = menu;

        // 2. Top Configuration Card
        _configCard = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = BgCard,
            Padding = new Padding(14, 10, 14, 10)
        };
        _configCard.Paint += (_, e) =>
            e.Graphics.DrawLine(new Pen(BorderSubtle), 0, _configCard.Height - 1, _configCard.Width, _configCard.Height - 1);

        var configStack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };

        var pathsTable = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        pathsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        pathsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        (_lblRegions, _txtRegions, _btnBrowseRegions) = AddFileRow(pathsTable, 0, _prefs.OfficialRegionsGeoJson, "GeoJSON|*.geojson;*.json");
        (_lblCustom, _txtCustom, _btnBrowseCustom) = AddFileRow(pathsTable, 1, _prefs.CustomZonesGeoJson, "GeoJSON|*.geojson;*.json");
        (_lblCities, _txtCities, _btnBrowseCities) = AddFileRow(pathsTable, 2, _prefs.CitiesGeoNamesFile, "GeoNames TXT/ZIP|*.txt;*.zip");

        // Auto-download presets row
        var dlFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };

        var cmbRegions = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 310, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 6, 2) };
        cmbRegions.DataSource = DataDownloader.RegionPresets;
        cmbRegions.DisplayMember = nameof(RegionSourcePreset.Label);

        _btnDlRegions = CreateModernButton("", primary: false);
        _btnDlRegions.Anchor = AnchorStyles.Left;
        _btnDlRegions.Margin = new Padding(0, 2, 18, 2);
        _btnDlRegions.Click += async (_, _) =>
        {
            var preset = (RegionSourcePreset)cmbRegions.SelectedItem!;
            _btnDlRegions.Enabled = false;
            SetProgressIndeterminate(true);
            Cursor = Cursors.WaitCursor;
            try
            {
                var progress = new Progress<string>(msg => _lblStatus.Text = msg);
                _txtRegions.Text = await DataDownloader.DownloadRegionsAsync(preset, progress);
                SavePreferences();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, L.T("DlgDownloadError"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { _btnDlRegions.Enabled = true; SetProgressIndeterminate(false); Cursor = Cursors.Default; }
        };

        var cmbCities = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 6, 2) };
        cmbCities.DataSource = DataDownloader.CityPresets;
        cmbCities.DisplayMember = nameof(CitySourcePreset.Label);

        _btnDlCities = CreateModernButton("", primary: false);
        _btnDlCities.Anchor = AnchorStyles.Left;
        _btnDlCities.Margin = new Padding(0, 2, 0, 2);
        _btnDlCities.Click += async (_, _) =>
        {
            var preset = (CitySourcePreset)cmbCities.SelectedItem!;
            _btnDlCities.Enabled = false;
            SetProgressIndeterminate(true);
            Cursor = Cursors.WaitCursor;
            try
            {
                var progress = new Progress<string>(msg => _lblStatus.Text = msg);
                _txtCities.Text = await DataDownloader.DownloadCitiesAsync(preset, progress);
                SavePreferences();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, L.T("DlgDownloadError"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally { _btnDlCities.Enabled = true; SetProgressIndeterminate(false); Cursor = Cursors.Default; }
        };

        dlFlow.Controls.AddRange([cmbRegions, _btnDlRegions, cmbCities, _btnDlCities]);

        // Options & actions row
        var optsFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };

        _lblTolerance = new Label { AutoSize = true, ForeColor = TextSecondary, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 6, 2) };
        _numTolerance = new NumericUpDown
        {
            DecimalPlaces = 1, Minimum = 0.5m, Maximum = 50m, Increment = 0.5m,
            Value = (decimal)_prefs.CityToleranceKm, Width = 68, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 16, 2)
        };

        _lblMinPop = new Label { AutoSize = true, ForeColor = TextSecondary, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 6, 2) };
        _numMinPop = new NumericUpDown
        {
            Minimum = 0, Maximum = 1000000, Increment = 500, ThousandsSeparator = true,
            Value = Math.Clamp(_prefs.MinCityPopulation, 0, 1000000), Width = 88, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 16, 2)
        };
        _numMinPop.Leave += async (_, _) => await ApplyDynamicPopulationFilterAsync();
        _numMinPop.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await ApplyDynamicPopulationFilterAsync();
            }
        };

        _chkPrioritizeCustom = new CheckBox
        {
            Checked = _prefs.PrioritizeCustomZones, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 2, 18, 2)
        };

        _btnExport = CreateModernButton("", primary: true);
        _btnExport.Anchor = AnchorStyles.Left;
        _btnExport.Margin = new Padding(0, 2, 8, 2);
        _btnExport.Click += (_, _) => SaveCsvDialog();

        _btnRename = CreateModernButton("", primary: false);
        _btnRename.Anchor = AnchorStyles.Left;
        _btnRename.Margin = new Padding(0, 2, 0, 2);
        _btnRename.Click += (_, _) => RenameSelectedFiles();

        optsFlow.Controls.AddRange([_lblTolerance, _numTolerance, _lblMinPop, _numMinPop, _chkPrioritizeCustom, _btnExport, _btnRename]);

        configStack.Controls.Add(pathsTable, 0, 0);
        configStack.Controls.Add(dlFlow, 0, 1);
        configStack.Controls.Add(optsFlow, 0, 2);
        _configCard.Controls.Add(configStack);

        // 3. Main SplitContainer: Top (1/3) = Sortable Results Table, Bottom (2/3) = Interactive Map
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
            BackColor = BgCanvas,
            Padding = new Padding(12, 8, 12, 8),
            AllowDrop = true
        };
        _split.DragEnter += HandleDragEnter;
        _split.DragDrop += HandleDragDrop;
        _split.Panel1.AllowDrop = true;
        _split.Panel1.DragEnter += HandleDragEnter;
        _split.Panel1.DragDrop += HandleDragDrop;

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            DataSource = _results,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            AllowDrop = true,
            BackgroundColor = BgCard,
            BorderStyle = BorderStyle.FixedSingle,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = BorderSubtle,
            EnableHeadersVisualStyles = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            RowTemplate = { Height = 30 }
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 250);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = TextPrimary;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 9.5f);
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
        _grid.ColumnHeadersHeight = 34;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(230, 242, 252);
        _grid.DefaultCellStyle.SelectionForeColor = TextPrimary;
        _grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        _grid.SelectionChanged += async (_, _) => await RenderSelectedRowOnMapAsync();
        _grid.DragEnter += HandleDragEnter;
        _grid.DragOver += HandleDragEnter;
        _grid.DragDrop += HandleDragDrop;
        _grid.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewColumn col in _grid.Columns)
                col.SortMode = DataGridViewColumnSortMode.Automatic;
            ApplyGridHeaders();
            ConfigureNearbyCitiesFill();
        };

        _mapView = new WebView2 { Dock = DockStyle.Fill };

        _split.Panel1.Controls.Add(_grid);
        _split.Panel2.Controls.Add(_mapView);

        // 4. Status Bar with Progress Bar
        var statusStrip = new StatusStrip { BackColor = BgCard, SizingGrip = true };
        _lblStatus = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = TextSecondary };
        _progressBar = new ToolStripProgressBar { Visible = false, Width = 180, Height = 14, Style = ProgressBarStyle.Continuous };
        var lblVer = new ToolStripStatusLabel($"v{AppVersion}") { ForeColor = TextSecondary };
        statusStrip.Items.AddRange([_lblStatus, _progressBar, lblVer]);

        Controls.Add(_split);
        Controls.Add(_configCard);
        Controls.Add(menu);
        Controls.Add(statusStrip);
    }

    // ======================== FILE RENAMING ========================

    private void RenameSelectedFiles()
    {
        var selected = _grid.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => r.DataBoundItem as AnalysisResult)
            .Where(r => r != null && !string.IsNullOrWhiteSpace(r.FullPath))
            .Cast<AnalysisResult>()
            .ToList();

        if (selected.Count == 0)
        {
            MessageBox.Show(L.T("DlgRenameNone"), L.T("DlgRenameTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var plan = selected.Select(item => (item, newName: BuildPrefixedFilename(item))).ToList();

        var previewLines = plan.Take(6).Select(p => $"{p.item.Filename}  →  {p.newName}").ToList();
        if (plan.Count > 6) previewLines.Add($"... (+{plan.Count - 6})");

        var confirm = MessageBox.Show(
            L.F("DlgRenameConfirm", plan.Count, string.Join("\n", previewLines)),
            L.T("DlgRenameTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes) return;

        int renamed = 0, skipped = 0;
        foreach (var (item, newName) in plan)
        {
            try
            {
                if (!File.Exists(item.FullPath)) { skipped++; continue; }
                string dir = Path.GetDirectoryName(item.FullPath)!;
                string newPath = Path.Combine(dir, newName);

                if (string.Equals(item.FullPath, newPath, StringComparison.OrdinalIgnoreCase) || File.Exists(newPath))
                {
                    skipped++;
                    continue;
                }

                File.Move(item.FullPath, newPath);
                item.FullPath = newPath;
                item.Filename = newName;
                renamed++;
            }
            catch
            {
                skipped++;
            }
        }

        _grid.Refresh();
        AutoSizeGridColumns();
        _lblStatus.Text = L.F("StatusRenamed", renamed, skipped);
    }

    private static string BuildPrefixedFilename(AnalysisResult item)
    {
        string primaryCountry = item.Country.Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        string countryCode = CountryToIso2(primaryCountry);
        string region = SanitizeFileToken(item.MainRegion);
        string city = SanitizeFileToken(item.StartingCity);

        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(countryCode))
        {
            sb.Append(countryCode);
            if (!string.IsNullOrEmpty(region)) sb.Append('_').Append(region);
        }
        else if (!string.IsNullOrEmpty(region))
        {
            sb.Append(region);
        }

        if (!string.IsNullOrEmpty(city))
        {
            if (sb.Length > 0) sb.Append('-');
            sb.Append(city);
        }

        if (sb.Length > 0) sb.Append('-');
        sb.Append(item.Filename);
        return sb.ToString();
    }

    private static string CountryToIso2(string country) => country.ToUpperInvariant() switch
    {
        "CANADA" or "CAN" or "CA" => "CA",
        "UNITED STATES" or "USA" or "US" => "US",
        "FRANCE" or "FRA" or "FR" => "FR",
        "ITALY" or "ITALIE" or "ITA" or "IT" => "IT",
        "MONACO" or "MCO" or "MC" => "MC",
        "SWITZERLAND" or "SUISSE" or "CHE" or "CH" => "CH",
        "SPAIN" or "ESPAGNE" or "ESP" or "ES" => "ES",
        "UNITED KINGDOM" or "GBR" or "GB" => "GB",
        "GERMANY" or "ALLEMAGNE" or "DEU" or "DE" => "DE",
        "BELGIUM" or "BELGIQUE" or "BEL" or "BE" => "BE",
        _ => SanitizeFileToken(country).ToUpperInvariant()
    };

    private static string SanitizeFileToken(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";

        // Expand common European ligatures & special letters before FormD
        string s = input
            .Replace("œ", "oe").Replace("Œ", "Oe")
            .Replace("æ", "ae").Replace("Æ", "Ae")
            .Replace("ß", "ss")
            .Replace("ø", "o").Replace("Ø", "O")
            .Replace("ł", "l").Replace("Ł", "L");

        // Strip accents / diacritics
        string normalized = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        s = sb.ToString().Normalize(NormalizationForm.FormC);

        // Convert spaces, underscores, and slashes to dash
        s = Regex.Replace(s, @"[\s_/\\]+", "-");
        // Remove apostrophes and any remaining non-alphanumeric/dash characters
        s = Regex.Replace(s, @"[^A-Za-z0-9\-]", "");
        // Collapse consecutive dashes and trim
        s = Regex.Replace(s, @"-{2,}", "-").Trim('-');
        return s;
    }

    // ======================== DYNAMIC POPULATION FILTER ========================

    private async Task ApplyDynamicPopulationFilterAsync()
    {
        if (int.TryParse(_numMinPop.Text.Replace(",", "").Replace(" ", "").Replace("\u00A0", ""), out int typed))
            _numMinPop.Value = Math.Clamp(typed, _numMinPop.Minimum, _numMinPop.Maximum);

        int minPop = (int)_numMinPop.Value;
        if (_prefs.MinCityPopulation == minPop && _results.Count == 0) return;

        _prefs.MinCityPopulation = minPop;
        SavePreferences();

        if (_results.Count == 0) return;

        foreach (var r in _results)
            r.ApplyPopulationFilter(minPop);

        _grid.Refresh();
        AutoSizeGridColumns();
        await RenderSelectedRowOnMapAsync();
    }

    // ======================== LOCALIZATION ========================

    private void SwitchLanguage(string lang)
    {
        L.SetLanguage(lang);
        _prefs.Language = L.CurrentLanguage;
        SavePreferences();
        ApplyLanguage();
        _ = UpdateMapLanguageAsync();
    }

    private void ApplyLanguage()
    {
        _miFile.Text = L.T("MenuFile");
        _miOpen.Text = L.T("MenuOpen");
        _miSave.Text = L.T("MenuSave");
        _miRename.Text = L.T("MenuRename");
        _miClear.Text = L.T("MenuClear");
        _miExit.Text = L.T("MenuExit");

        _miView.Text = L.T("MenuView");
        _miToggleConfig.Text = L.T("MenuShowConfig");
        _miStreet.Text = L.T("MenuMapStreet");
        _miSatellite.Text = L.T("MenuMapSatellite");

        _miLang.Text = L.T("MenuLang");
        _miLangEn.Checked = !L.IsFrench;
        _miLangFr.Checked = L.IsFrench;

        _miHelp.Text = L.T("MenuHelp");
        _miAbout.Text = L.T("MenuAbout");

        _lblRegions.Text = L.T("LblOfficialRegions");
        _lblCustom.Text = L.T("LblCustomZones");
        _lblCities.Text = L.T("LblCities");
        _btnBrowseRegions.Text = L.T("BtnBrowse");
        _btnBrowseCustom.Text = L.T("BtnBrowse");
        _btnBrowseCities.Text = L.T("BtnBrowse");

        _btnDlRegions.Text = L.T("BtnDownloadRegions");
        _btnDlCities.Text = L.T("BtnDownloadCities");
        _lblTolerance.Text = L.T("LblTolerance");
        _lblMinPop.Text = L.T("LblMinPop");
        _chkPrioritizeCustom.Text = L.T("ChkPrioritizeCustom");
        _btnExport.Text = L.T("BtnExportCsv");
        _btnRename.Text = L.T("BtnRenameSelected");

        ApplyGridHeaders();
        if (_results.Count == 0) _lblStatus.Text = L.T("StatusReady");
    }

    private void ApplyGridHeaders()
    {
        if (_grid.Columns.Count == 0) return;
        SetColHeader(nameof(AnalysisResult.Filename), L.T("ColFilename"));
        SetColHeader(nameof(AnalysisResult.Country), L.T("ColCountry"));
        SetColHeader(nameof(AnalysisResult.MainRegion), L.T("ColMainRegion"));
        SetColHeader(nameof(AnalysisResult.AllRegionsCrossed), L.T("ColRegionsCrossed"));
        SetColHeader(nameof(AnalysisResult.StartingCity), L.T("ColStartingCity"));
        SetColHeader(nameof(AnalysisResult.DistanceFromStartCityKm), L.T("ColStartDist"));
        SetColHeader(nameof(AnalysisResult.NearbyCities), L.T("ColNearbyCities"));
    }

    private void SetColHeader(string propName, string headerText)
    {
        if (_grid.Columns.Contains(propName))
            _grid.Columns[propName]!.HeaderText = headerText;
    }

    private void ConfigureNearbyCitiesFill()
    {
        if (_grid.Columns.Contains(nameof(AnalysisResult.NearbyCities)))
        {
            var col = _grid.Columns[nameof(AnalysisResult.NearbyCities)]!;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            col.MinimumWidth = 180;
        }
    }

    private void AutoSizeGridColumns()
    {
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            if (col.Name == nameof(AnalysisResult.NearbyCities))
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                col.MinimumWidth = 180;
            }
            else
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
                int w = Math.Clamp(col.Width, 75, 280);
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                col.Width = w;
            }
        }
    }

    private (Label, TextBox, FluentButton) AddFileRow(TableLayoutPanel panel, int row, string initialValue, string filter)
    {
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        var lbl = new Label { AutoSize = true, ForeColor = TextSecondary, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        panel.Controls.Add(lbl, 0, row);

        var tb = new TextBox { Text = initialValue, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0) };
        panel.Controls.Add(tb, 1, row);

        var btn = CreateModernButton("", primary: false);
        btn.Anchor = AnchorStyles.Left;
        btn.Margin = new Padding(0);
        btn.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog { Filter = filter };
            if (ofd.ShowDialog() == DialogResult.OK) { tb.Text = ofd.FileName; SavePreferences(); }
        };
        panel.Controls.Add(btn, 2, row);
        return (lbl, tb, btn);
    }

    private static FluentButton CreateModernButton(string text, bool primary) => new()
    {
        Text = text, IsPrimary = primary, Height = 28, AutoSize = true, MinimumSize = new Size(88, 28)
    };

    private void SetProgressIndeterminate(bool active)
    {
        _progressBar.Visible = active;
        _progressBar.Style = active ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        _progressBar.MarqueeAnimationSpeed = active ? 30 : 0;
    }

    private async Task OpenFilesDialogAsync()
    {
        using var ofd = new OpenFileDialog { Multiselect = true, Filter = L.T("FilterTracks") };
        if (ofd.ShowDialog() == DialogResult.OK)
            await ProcessFilesAsync(ofd.FileNames);
    }

    private void SaveCsvDialog()
    {
        if (_results.Count == 0)
        {
            MessageBox.Show(L.T("DlgNoResults"), L.T("DlgExportTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var sfd = new SaveFileDialog { Filter = L.T("FilterCsv"), FileName = "tracks_regions.csv" };
        if (sfd.ShowDialog() == DialogResult.OK)
        {
            GeoEngine.WriteCsv(sfd.FileName, _results);
            _lblStatus.Text = L.F("StatusExported", _results.Count, sfd.FileName);
        }
    }

    private async Task ProcessFilesAsync(string[] paths)
    {
        SavePreferences();
        var validExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".gpx", ".tcx", ".fit" };
        var files = paths.Where(p => validExts.Contains(Path.GetExtension(p))).ToList();
        if (files.Count == 0) return;

        _lblStatus.Text = L.F("StatusLoadingDatasets", files.Count);
        SetProgressIndeterminate(true);
        Cursor = Cursors.WaitCursor;

        var progress = new Progress<(int current, int total, string filename)>(p =>
        {
            if (_progressBar.Style != ProgressBarStyle.Continuous)
            {
                _progressBar.Style = ProgressBarStyle.Continuous;
                _progressBar.Minimum = 0;
                _progressBar.Maximum = p.total;
            }
            _progressBar.Value = Math.Min(p.current, p.total);
            _lblStatus.Text = L.F("StatusProcessingFile", p.current, p.total, p.filename);
        });

        try
        {
            int regionCount = 0, cityCount = 0;
            var batch = await Task.Run(() =>
            {
                var engine = new GeoEngine();
                engine.LoadRegions(_prefs.OfficialRegionsGeoJson, isCustom: false);
                engine.LoadRegions(_prefs.CustomZonesGeoJson, isCustom: true);
                engine.LoadGeoNamesCities(_prefs.CitiesGeoNamesFile);

                regionCount = engine.LoadedRegionCount;
                cityCount = engine.LoadedCityCount;

                var list = new List<AnalysisResult>(files.Count);
                for (int i = 0; i < files.Count; i++)
                {
                    var f = files[i];
                    ((IProgress<(int, int, string)>)progress).Report((i + 1, files.Count, Path.GetFileName(f)));
                    var pts = TrackParser.Parse(f);
                    list.Add(engine.AnalyzeTrack(f, pts, _prefs.CityToleranceKm, _prefs.PrioritizeCustomZones, _prefs.MinCityPopulation));
                }
                return list;
            });

            foreach (var r in batch) _results.Add(r);

            AutoSizeGridColumns();

            if (_grid.Rows.Count > 0)
            {
                _grid.ClearSelection();
                _grid.Rows[_grid.Rows.Count - 1].Selected = true;
                await RenderSelectedRowOnMapAsync();
            }

            _lblStatus.Text = L.F("StatusProcessedSummary", batch.Count, regionCount, cityCount, _results.Count);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, L.T("DlgError"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            _lblStatus.Text = L.T("StatusErrorProcessing");
        }
        finally
        {
            SetProgressIndeterminate(false);
            Cursor = Cursors.Default;
        }
    }

    // ======================== INTERACTIVE MAP (WebView2 + Leaflet) ========================

    private async Task InitializeMapAsync()
    {
        try
        {
            await _mapView.EnsureCoreWebView2Async();
            _mapView.CoreWebView2.Settings.UserAgent = $"TrackRegionizer/{AppVersion}";
            _mapView.CoreWebView2.WebMessageReceived += async (_, e) =>
            {
                if (e.TryGetWebMessageAsString() == "loadAllRegions")
                    await SendAllRegionsToMapAsync();
            };

            _mapView.NavigateToString(MapHtmlTemplate);
            _mapView.NavigationCompleted += async (_, _) =>
            {
                _mapReady = true;
                await UpdateMapLanguageAsync();
                await RenderSelectedRowOnMapAsync();
            };
        }
        catch (Exception ex)
        {
            _lblStatus.Text = L.F("StatusMapUnavailable", ex.Message);
        }
    }

    private async Task UpdateMapLanguageAsync()
    {
        if (!_mapReady) return;
        var strings = new
        {
            street = L.T("MapStreet"),
            satellite = L.T("MapSatellite"),
            allRegionsOff = L.T("MapAllRegionsOff"),
            allRegionsOn = L.T("MapAllRegionsOn"),
            crossedRegions = L.T("MapCrossedRegions"),
            clickToLoad = L.T("MapClickToLoad"),
            loadingRegions = L.T("MapLoadingRegions"),
            noRegions = L.T("MapNoRegions"),
            trackStart = L.T("MapTrackStart")
        };
        await _mapView.ExecuteScriptAsync($"window.setMapLanguage({JsonSerializer.Serialize(strings)});");
    }

    private async Task SendAllRegionsToMapAsync()
    {
        if (!_mapReady) return;
        SavePreferences();

        _lblStatus.Text = L.T("StatusLoadingAllRegions");
        SetProgressIndeterminate(true);

        try
        {
            string layersJson = await Task.Run(() =>
            {
                var grouped = new Dictionary<string, JsonArray>(StringComparer.OrdinalIgnoreCase);

                void AddGeoJsonFile(string path, string prefix)
                {
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
                    var root = JsonNode.Parse(File.ReadAllText(path));
                    if (root?["features"] is not JsonArray features) return;

                    foreach (var f in features)
                    {
                        if (f == null) continue;
                        var props = f["properties"];
                        string group = props?["shapeGroup"]?.GetValue<string>()
                                    ?? props?["COUNTRY"]?.GetValue<string>()
                                    ?? props?["GID_0"]?.GetValue<string>()
                                    ?? "";

                        string layerName = string.IsNullOrWhiteSpace(group) ? prefix : $"{prefix}: {group}";

                        if (!grouped.TryGetValue(layerName, out var arr))
                        {
                            arr = new JsonArray();
                            grouped[layerName] = arr;
                        }
                        arr.Add(f.DeepClone());
                    }
                }

                AddGeoJsonFile(_prefs.OfficialRegionsGeoJson, L.IsFrench ? "Officielles" : "Official");
                AddGeoJsonFile(_prefs.CustomZonesGeoJson, L.IsFrench ? "Zones perso" : "Custom Zones");

                var result = new JsonArray();
                foreach (var kv in grouped.OrderBy(k => k.Key))
                {
                    result.Add(new JsonObject
                    {
                        ["name"] = kv.Key,
                        ["isCustom"] = kv.Key.StartsWith("Custom", StringComparison.OrdinalIgnoreCase) || kv.Key.StartsWith("Zones", StringComparison.OrdinalIgnoreCase),
                        ["geojson"] = new JsonObject
                        {
                            ["type"] = "FeatureCollection",
                            ["features"] = kv.Value
                        }
                    });
                }
                return result.ToJsonString();
            });

            await _mapView.ExecuteScriptAsync($"window.setAllRegionLayers({layersJson});");
            _lblStatus.Text = L.T("StatusAllRegionsLoaded");
        }
        catch (Exception ex)
        {
            _lblStatus.Text = L.F("StatusAllRegionsFailed", ex.Message);
        }
        finally
        {
            SetProgressIndeterminate(false);
        }
    }

    private async Task SetMapLayerAsync(string layer)
    {
        if (!_mapReady) return;
        await _mapView.ExecuteScriptAsync($"window.setBaseLayer('{layer}');");
    }

    private async Task ClearMapAsync()
    {
        if (!_mapReady) return;
        await _mapView.ExecuteScriptAsync("window.clearMap();");
    }

    private async Task RenderSelectedRowOnMapAsync()
    {
        if (!_mapReady || _grid.SelectedRows.Count == 0) return;
        var item = (_grid.CurrentRow?.DataBoundItem as AnalysisResult)
                   ?? (_grid.SelectedRows[0].DataBoundItem as AnalysisResult);
        if (item == null) return;

        var payload = new
        {
            track = item.MapTrackPoints.Select(p => new[] { p.Lat, p.Lon }),
            cities = item.MapNearbyCities.Select(c => new { name = c.Name, lat = c.Lat, lon = c.Lon }),
            startCity = item.MapStartCity == null ? null : new { name = item.MapStartCity.Name, lat = item.MapStartCity.Lat, lon = item.MapStartCity.Lon },
            regionsGeoJson = string.IsNullOrWhiteSpace(item.MapRegionsGeoJson)
                ? (JsonElement?)null
                : JsonSerializer.Deserialize<JsonElement>(item.MapRegionsGeoJson)
        };

        string json = JsonSerializer.Serialize(payload);
        await _mapView.ExecuteScriptAsync($"window.renderTrack({json});");
    }

    private const string MapHtmlTemplate = """
        <!DOCTYPE html>
        <html>
        <head>
          <meta charset="utf-8" />
          <link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css" />
          <script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"></script>
          <style>
            html, body, #map { height: 100%; width: 100%; margin: 0; padding: 0; font-family: 'Segoe UI', sans-serif; }
            .city-label {
              background: rgba(255, 255, 255, 0.92);
              border: 1px solid #0067C0;
              border-radius: 4px;
              color: #1A1A1A;
              font-size: 11px;
              font-weight: 600;
              padding: 1px 5px;
              box-shadow: 0 1px 3px rgba(0,0,0,0.2);
            }
            .region-label {
              background: rgba(0, 103, 192, 0.88);
              border: none;
              border-radius: 4px;
              color: #FFFFFF;
              font-size: 11px;
              padding: 2px 6px;
            }
            .regions-control { position: relative; }
            .regions-btn {
              display: inline-flex;
              align-items: center;
              gap: 7px;
              background: #F5F5F5;
              border: 1px solid rgba(0,0,0,0.22);
              border-radius: 6px;
              padding: 6px 11px;
              font-family: 'Segoe UI', sans-serif;
              font-size: 12px;
              font-weight: 600;
              color: #555555;
              cursor: pointer;
              box-shadow: 0 1px 4px rgba(0,0,0,0.16);
            }
            .regions-btn:hover { background: #EBEBEB; }
            .regions-btn.active {
              background: #E6F2FC;
              border-color: #0067C0;
              color: #004E94;
            }
            .state-dot {
              width: 8px;
              height: 8px;
              border-radius: 50%;
              background: #A0A0A0;
              display: inline-block;
            }
            .regions-btn.active .state-dot { background: #0067C0; }
            .regions-dropdown {
              display: none;
              position: absolute;
              right: 0;
              top: 34px;
              background: #FFFFFF;
              border: 1px solid #D4D4D4;
              border-radius: 6px;
              padding: 8px 10px;
              min-width: 220px;
              max-height: 260px;
              overflow-y: auto;
              box-shadow: 0 4px 12px rgba(0,0,0,0.18);
              font-size: 12px;
              z-index: 1000;
            }
            .regions-dropdown.open { display: block; }
            .regions-dropdown label {
              display: flex;
              align-items: center;
              gap: 7px;
              padding: 4px 2px;
              cursor: pointer;
              white-space: nowrap;
            }
            .regions-dropdown hr { border: 0; border-top: 1px solid #E5E5E5; margin: 6px 0; }
            .swatch { width: 10px; height: 10px; border-radius: 2px; display: inline-block; flex-shrink: 0; }
          </style>
        </head>
        <body>
          <div id="map"></div>
          <script>
            let i18n = {
              street: 'Street (Esri)', satellite: 'Satellite (Esri)',
              allRegionsOff: 'All Regions (Off) ▾', allRegionsOn: 'All Regions (On) ▾',
              crossedRegions: 'Crossed Regions (Track)',
              clickToLoad: 'Click to load all regions...', loadingRegions: 'Loading regions...',
              noRegions: 'No region files configured.', trackStart: 'Track Start'
            };

            const street = L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}', {
              maxZoom: 19, attribution: 'Tiles &copy; Esri'
            });
            const satellite = L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
              maxZoom: 19, attribution: 'Tiles &copy; Esri'
            });

            const map = L.map('map', { center: [45.45, -73.45], zoom: 9, layers: [street] });
            let layerControl = L.control.layers({ [i18n.street]: street, [i18n.satellite]: satellite }, null, { collapsed: false }).addTo(map);

            const trackGroup = L.featureGroup().addTo(map);
            const crossedRegionsGroup = L.featureGroup().addTo(map);
            const allRegionLayers = {};
            let allRegionsLoaded = false;

            function updateRegionsButtonState() {
              const btn = document.getElementById('btnAllRegions');
              if (!btn) return;
              const anyVisible = Object.values(allRegionLayers).some(entry => map.hasLayer(entry.layer));
              btn.classList.toggle('active', anyVisible);
              btn.innerHTML = `<span class="state-dot"></span><span>${anyVisible ? i18n.allRegionsOn : i18n.allRegionsOff}</span>`;
            }

            const RegionsControl = L.Control.extend({
              options: { position: 'topright' },
              onAdd: function() {
                const container = L.DomUtil.create('div', 'regions-control');
                L.DomEvent.disableClickPropagation(container);
                L.DomEvent.disableScrollPropagation(container);

                const btn = L.DomUtil.create('button', 'regions-btn', container);
                btn.id = 'btnAllRegions';
                btn.innerHTML = `<span class="state-dot"></span><span>${i18n.allRegionsOff}</span>`;

                const menu = L.DomUtil.create('div', 'regions-dropdown', container);
                menu.id = 'regionsDropdown';
                menu.innerHTML = `
                  <label>
                    <input type="checkbox" id="chkCrossed" checked />
                    <span class="swatch" style="background:#0067C0;"></span>
                    <span id="lblCrossed">${i18n.crossedRegions}</span>
                  </label>
                  <hr />
                  <div id="allLayersList" style="color:#666;">${i18n.clickToLoad}</div>
                `;

                btn.onclick = () => {
                  const isOpen = menu.classList.toggle('open');
                  if (isOpen && !allRegionsLoaded && window.chrome && window.chrome.webview) {
                    document.getElementById('allLayersList').innerText = i18n.loadingRegions;
                    window.chrome.webview.postMessage('loadAllRegions');
                  }
                };

                menu.querySelector('#chkCrossed').onchange = (e) => {
                  if (e.target.checked) map.addLayer(crossedRegionsGroup);
                  else map.removeLayer(crossedRegionsGroup);
                };

                return container;
              }
            });
            map.addControl(new RegionsControl());

            window.setMapLanguage = function(strings) {
              i18n = strings;
              map.removeControl(layerControl);
              layerControl = L.control.layers({ [i18n.street]: street, [i18n.satellite]: satellite }, null, { collapsed: false }).addTo(map);
              const topRight = layerControl.getContainer().parentNode;
              if (topRight) topRight.insertBefore(layerControl.getContainer(), topRight.firstChild);

              updateRegionsButtonState();
              const lbl = document.getElementById('lblCrossed');
              if (lbl) lbl.innerText = i18n.crossedRegions;
              if (!allRegionsLoaded) {
                const listEl = document.getElementById('allLayersList');
                if (listEl) listEl.innerText = i18n.clickToLoad;
              }
            };

            const palette = ['#2F9E44', '#7048E8', '#D9480F', '#0B7285', '#C2255C', '#E67700'];

            window.setAllRegionLayers = function(layersData) {
              Object.values(allRegionLayers).forEach(entry => map.removeLayer(entry.layer));
              for (const k in allRegionLayers) delete allRegionLayers[k];

              const listEl = document.getElementById('allLayersList');
              listEl.innerHTML = '';

              if (!layersData || layersData.length === 0) {
                listEl.innerText = i18n.noRegions;
                updateRegionsButtonState();
                return;
              }

              layersData.forEach((item, idx) => {
                const color = item.isCustom ? '#C2255C' : palette[idx % palette.length];
                const layer = L.geoJSON(item.geojson, {
                  style: {
                    color: color,
                    weight: item.isCustom ? 2 : 1,
                    fillColor: color,
                    fillOpacity: item.isCustom ? 0.14 : 0.06
                  },
                  onEachFeature: (f, l) => {
                    const p = f.properties || {};
                    const label = p.name || p.NAME || p.shapeName || p.RES_NM_REG || p.MRC_NM_MRC || p.NAME_2 || p.NAME_1 || 'Region';
                    l.bindTooltip(label, { sticky: true, className: 'region-label' });
                  }
                });

                allRegionLayers[item.name] = { layer, color };
                map.addLayer(layer);

                const lbl = document.createElement('label');
                lbl.innerHTML = `
                  <input type="checkbox" checked />
                  <span class="swatch" style="background:${color};"></span>
                  <span>${item.name}</span>
                `;
                lbl.querySelector('input').onchange = (e) => {
                  if (e.target.checked) map.addLayer(layer);
                  else map.removeLayer(layer);
                  updateRegionsButtonState();
                };
                listEl.appendChild(lbl);
              });

              allRegionsLoaded = true;
              updateRegionsButtonState();
            };

            window.setBaseLayer = function(mode) {
              if (mode === 'satellite') { map.removeLayer(street); map.addLayer(satellite); }
              else { map.removeLayer(satellite); map.addLayer(street); }
            };

            window.clearMap = function() {
              trackGroup.clearLayers();
              crossedRegionsGroup.clearLayers();
            };

            window.renderTrack = function(data) {
              trackGroup.clearLayers();
              crossedRegionsGroup.clearLayers();

              if (data.regionsGeoJson) {
                L.geoJSON(data.regionsGeoJson, {
                  style: f => ({
                    color: f.properties.isMain ? '#0067C0' : '#5C7CFA',
                    weight: f.properties.isMain ? 2.5 : 1.5,
                    dashArray: f.properties.isMain ? null : '5,5',
                    fillColor: f.properties.isMain ? '#0067C0' : '#748FFC',
                    fillOpacity: f.properties.isMain ? 0.16 : 0.08
                  }),
                  onEachFeature: (f, layer) => {
                    if (f.properties && f.properties.name) {
                      layer.bindTooltip(f.properties.name, { sticky: true, className: 'region-label' });
                    }
                  }
                }).addTo(crossedRegionsGroup);
              }

              if (data.track && data.track.length > 0) {
                L.polyline(data.track, { color: '#FFFFFF', weight: 6, opacity: 0.85 }).addTo(trackGroup);
                const trackLine = L.polyline(data.track, { color: '#E8590C', weight: 3.5, opacity: 1.0 }).addTo(trackGroup);

                L.circleMarker(data.track[0], {
                  radius: 6, color: '#FFFFFF', weight: 2, fillColor: '#2B8A3E', fillOpacity: 1
                }).bindTooltip(i18n.trackStart).addTo(trackGroup);

                map.fitBounds(trackLine.getBounds(), { padding: [35, 35] });
              }

              if (data.cities) {
                data.cities.forEach(c => {
                  L.circleMarker([c.lat, c.lon], {
                    radius: 4.5, color: '#FFFFFF', weight: 1.5, fillColor: '#0067C0', fillOpacity: 1
                  })
                  .bindTooltip(c.name, { permanent: true, direction: 'top', offset: [0, -6], className: 'city-label' })
                  .addTo(trackGroup);
                });
              }
            };
          </script>
        </body>
        </html>
""";

    private void LoadPreferences()
    {
        if (!File.Exists(PrefsPath)) return;
        try { _prefs = JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(PrefsPath)) ?? new(); }
        catch { _prefs = new(); }
    }

    private void SavePreferences()
    {
        if (int.TryParse(_numMinPop.Text.Replace(",", "").Replace(" ", "").Replace("\u00A0", ""), out int typed))
            _numMinPop.Value = Math.Clamp(typed, _numMinPop.Minimum, _numMinPop.Maximum);

        _prefs.OfficialRegionsGeoJson = _txtRegions.Text.Trim();
        _prefs.CustomZonesGeoJson = _txtCustom.Text.Trim();
        _prefs.CitiesGeoNamesFile = _txtCities.Text.Trim();
        _prefs.CityToleranceKm = (double)_numTolerance.Value;
        _prefs.MinCityPopulation = (int)_numMinPop.Value;
        _prefs.PrioritizeCustomZones = _chkPrioritizeCustom.Checked;
        _prefs.Language = L.CurrentLanguage;

        Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!);
        File.WriteAllText(PrefsPath, JsonSerializer.Serialize(_prefs, new JsonSerializerOptions { WriteIndented = true }));
    }

    private class FluentMenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(230, 242, 252);
        public override Color MenuItemBorder => Color.FromArgb(0, 103, 192);
        public override Color MenuBorder => BorderSubtle;
        public override Color ToolStripDropDownBackground => BgCard;
        public override Color ImageMarginGradientBegin => BgCard;
        public override Color ImageMarginGradientMiddle => BgCard;
        public override Color ImageMarginGradientEnd => BgCard;
    }
}

/// <summary>Modern Windows 11 rounded Fluent button with hover and press states.</summary>
public class FluentButton : Button
{
    public bool IsPrimary { get; set; }
    private bool _hovered;
    private bool _pressed;

    public FluentButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Padding = new Padding(12, 0, 12, 0);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.White);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = RoundedRect(rect, 6);

        Color fill, border, text;
        if (!Enabled)
        {
            fill = Color.FromArgb(240, 240, 240);
            border = Color.FromArgb(220, 220, 220);
            text = Color.FromArgb(150, 150, 150);
        }
        else if (IsPrimary)
        {
            fill = _pressed ? Color.FromArgb(0, 78, 148) : _hovered ? Color.FromArgb(0, 90, 170) : Color.FromArgb(0, 103, 192);
            border = fill;
            text = Color.White;
        }
        else
        {
            fill = _pressed ? Color.FromArgb(236, 236, 236) : _hovered ? Color.FromArgb(245, 245, 245) : Color.FromArgb(251, 251, 251);
            border = Color.FromArgb(212, 212, 212);
            text = Color.FromArgb(26, 26, 26);
        }

        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);

        TextRenderer.DrawText(g, Text, Font, rect, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>BindingList supporting native DataGridView column-header sorting.</summary>
public class SortableBindingList<T> : BindingList<T>
{
    private bool _isSorted;
    private PropertyDescriptor? _sortProperty;
    private ListSortDirection _sortDirection;

    protected override bool SupportsSortingCore => true;
    protected override bool IsSortedCore => _isSorted;
    protected override PropertyDescriptor? SortPropertyCore => _sortProperty;
    protected override ListSortDirection SortDirectionCore => _sortDirection;

    protected override void ApplySortCore(PropertyDescriptor prop, ListSortDirection direction)
    {
        if (Items is not List<T> list) return;

        list.Sort((a, b) =>
        {
            var va = prop.GetValue(a);
            var vb = prop.GetValue(b);
            int cmp = Comparer<object>.Default.Compare(va, vb);
            return direction == ListSortDirection.Ascending ? cmp : -cmp;
        });

        _sortProperty = prop;
        _sortDirection = direction;
        _isSorted = true;
        OnListChanged(new ListChangedEventArgs(ListChangedType.Reset, -1));
    }

    protected override void RemoveSortCore() => _isSorted = false;
}