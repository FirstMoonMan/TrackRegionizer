namespace TrackRegionizer;

public static class L
{
    public static string CurrentLanguage { get; private set; } = "en";
    public static bool IsFrench => CurrentLanguage.Equals("fr", StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string lang)
    {
        CurrentLanguage = lang.Equals("fr", StringComparison.OrdinalIgnoreCase) ? "fr" : "en";
    }

    public static string T(string key)
    {
        var dict = IsFrench ? Fr : En;
        return dict.TryGetValue(key, out var val) ? val : key;
    }

    public static string F(string key, params object[] args) => string.Format(T(key), args);

    private static readonly Dictionary<string, string> En = new()
    {
        // Menus
        ["MenuFile"] = "&File",
        ["MenuOpen"] = "&Open Track Files...",
        ["MenuSave"] = "&Save / Export CSV...",
        ["MenuClear"] = "&Clear Results",
        ["MenuExit"] = "E&xit",
        ["MenuView"] = "&View",
        ["MenuShowConfig"] = "Show &Data Sources Panel",
        ["MenuMapStreet"] = "Map: &Street (Esri)",
        ["MenuMapSatellite"] = "Map: S&atellite (Esri)",
        ["MenuLang"] = "&Language",
        ["MenuHelp"] = "&Help",
        ["MenuAbout"] = "&About TrackRegionizer",
        ["MenuRename"] = "&Rename Selected Files...",
        ["BtnRenameSelected"] = "Rename Selected...",
        ["DlgRenameTitle"] = "Rename Selected Files",
        ["DlgRenameNone"] = "Select one or more rows in the table first.",
        ["DlgRenameConfirm"] = "Rename {0} file(s) on disk?\n\nPreview:\n{1}",
        ["StatusRenamed"] = "Renamed {0} file(s) ({1} skipped/errors).",

        // Labels & Buttons
        ["LblOfficialRegions"] = "Official Regions (GeoJSON)",
        ["LblCustomZones"] = "Custom Zones (GeoJSON)",
        ["LblCities"] = "Cities (GeoNames TSV)",
        ["BtnBrowse"] = "Browse...",
        ["BtnDownloadRegions"] = "Download Regions",
        ["BtnDownloadCities"] = "Download Cities",
        ["LblTolerance"] = "City Tolerance (km):",
        ["LblMinPop"] = "Min Population:",
        ["ChkPrioritizeCustom"] = "Prioritize Custom Zones",
        ["BtnExportCsv"] = "Export CSV...",

        // Table Columns
        ["ColFilename"] = "Filename",
        ["ColCountry"] = "Country",
        ["ColMainRegion"] = "Main Region",
        ["ColRegionsCrossed"] = "Regions Crossed",
        ["ColStartingCity"] = "Starting City",
        ["ColStartDist"] = "Start Dist (km)",
        ["ColNearbyCities"] = "Nearby Cities",

        // Status & Progress
        ["StatusReady"] = "Ready — drag & drop .gpx, .tcx, or .fit files onto the table, or use File > Open.",
        ["StatusLoadingDatasets"] = "Loading geographic datasets for {0} file(s)...",
        ["StatusProcessingFile"] = "Processing {0}/{1}: {2}",
        ["StatusProcessedSummary"] = "Processed {0} file(s) ({1:N0} regions, {2:N0} cities). Total rows: {3}.",
        ["StatusExported"] = "Exported {0} row(s) to {1}",
        ["StatusLoadingAllRegions"] = "Loading all available region layers onto map...",
        ["StatusAllRegionsLoaded"] = "All region layers loaded on map.",
        ["StatusAllRegionsFailed"] = "Failed to load all regions: {0}",
        ["StatusErrorProcessing"] = "Error during processing.",
        ["StatusMapUnavailable"] = "Map unavailable (WebView2): {0}",

        // Dialogs
        ["DlgAboutTitle"] = "About TrackRegionizer",
        ["DlgAboutBody"] = "TrackRegionizer v{0}\nAuthor: François Luneau\n\nNative Windows 11 GPX / TCX / FIT Region & City Classifier.\nMaps powered by Esri World Street Map & World Imagery.",
        ["DlgNoResults"] = "No results to export.",
        ["DlgExportTitle"] = "Export CSV",
        ["DlgDownloadError"] = "Download Error",
        ["DlgError"] = "Error",
        ["FilterTracks"] = "Track Files (*.gpx;*.tcx;*.fit)|*.gpx;*.tcx;*.fit|All Files|*.*",
        ["FilterCsv"] = "CSV File|*.csv",

        // Map UI
        ["MapStreet"] = "Street (Esri)",
        ["MapSatellite"] = "Satellite (Esri)",
        ["MapAllRegions"] = "All Regions ▾",
        ["MapAllRegionsOff"] = "All Regions (Off) ▾",
        ["MapAllRegionsOn"] = "All Regions (On) ▾",
        ["MapCrossedRegions"] = "Crossed Regions (Track)",
        ["MapClickToLoad"] = "Click to load all regions...",
        ["MapLoadingRegions"] = "Loading regions...",
        ["MapNoRegions"] = "No region files configured.",
        ["MapTrackStart"] = "Track Start"
    };

    private static readonly Dictionary<string, string> Fr = new()
    {
        // Menus
        ["MenuFile"] = "&Fichier",
        ["MenuOpen"] = "&Ouvrir des tracés...",
        ["MenuSave"] = "&Enregistrer / Exporter CSV...",
        ["MenuClear"] = "&Effacer les résultats",
        ["MenuExit"] = "&Quitter",
        ["MenuView"] = "&Affichage",
        ["MenuShowConfig"] = "Afficher le panneau &Sources de données",
        ["MenuMapStreet"] = "Carte : &Rues (Esri)",
        ["MenuMapSatellite"] = "Carte : &Satellite (Esri)",
        ["MenuLang"] = "&Langue",
        ["MenuHelp"] = "&Aide",
        ["MenuAbout"] = "À &propos de TrackRegionizer",
        ["MenuRename"] = "&Renommer les fichiers sélectionnés...",
        ["BtnRenameSelected"] = "Renommer sélection...",
        ["DlgRenameTitle"] = "Renommer les fichiers sélectionnés",
        ["DlgRenameNone"] = "Sélectionnez d'abord une ou plusieurs lignes dans le tableau.",
        ["DlgRenameConfirm"] = "Renommer {0} fichier(s) sur le disque ?\n\nAperçu :\n{1}",
        ["StatusRenamed"] = "{0} fichier(s) renommé(s) ({1} ignoré(s)/erreur(s)).",

        // Labels & Buttons
        ["LblOfficialRegions"] = "Régions officielles (GeoJSON)",
        ["LblCustomZones"] = "Zones personnalisées (GeoJSON)",
        ["LblCities"] = "Villes (GeoNames TSV)",
        ["BtnBrowse"] = "Parcourir...",
        ["BtnDownloadRegions"] = "Télécharger régions",
        ["BtnDownloadCities"] = "Télécharger villes",
        ["LblTolerance"] = "Tolérance villes (km) :",
        ["LblMinPop"] = "Pop. minimale :",
        ["ChkPrioritizeCustom"] = "Prioriser zones personnalisées",
        ["BtnExportCsv"] = "Exporter CSV...",

        // Table Columns
        ["ColFilename"] = "Fichier",
        ["ColCountry"] = "Pays",
        ["ColMainRegion"] = "Région principale",
        ["ColRegionsCrossed"] = "Régions traversées",
        ["ColStartingCity"] = "Ville de départ",
        ["ColStartDist"] = "Dist. départ (km)",
        ["ColNearbyCities"] = "Villes à proximité",

        // Status & Progress
        ["StatusReady"] = "Prêt — glissez-déposez des fichiers .gpx, .tcx ou .fit dans le tableau, ou utilisez Fichier > Ouvrir.",
        ["StatusLoadingDatasets"] = "Chargement des données géographiques pour {0} fichier(s)...",
        ["StatusProcessingFile"] = "Traitement {0}/{1} : {2}",
        ["StatusProcessedSummary"] = "{0} fichier(s) traité(s) ({1:N0} régions, {2:N0} villes). Total : {3} ligne(s).",
        ["StatusExported"] = "{0} ligne(s) exportée(s) vers {1}",
        ["StatusLoadingAllRegions"] = "Chargement de toutes les couches de régions sur la carte...",
        ["StatusAllRegionsLoaded"] = "Toutes les couches de régions ont été chargées.",
        ["StatusAllRegionsFailed"] = "Échec du chargement des régions : {0}",
        ["StatusErrorProcessing"] = "Erreur lors du traitement.",
        ["StatusMapUnavailable"] = "Carte indisponible (WebView2) : {0}",

        // Dialogs
        ["DlgAboutTitle"] = "À propos de TrackRegionizer",
        ["DlgAboutBody"] = "TrackRegionizer v{0}\nAuteur : François Luneau\n\nClassificateur natif Windows 11 de régions et villes pour fichiers GPX / TCX / FIT.\nCartes fournies par Esri World Street Map et World Imagery.",
        ["DlgNoResults"] = "Aucun résultat à exporter.",
        ["DlgExportTitle"] = "Exporter CSV",
        ["DlgDownloadError"] = "Erreur de téléchargement",
        ["DlgError"] = "Erreur",
        ["FilterTracks"] = "Fichiers de tracé (*.gpx;*.tcx;*.fit)|*.gpx;*.tcx;*.fit|Tous les fichiers|*.*",
        ["FilterCsv"] = "Fichier CSV|*.csv",

        // Map UI
        ["MapStreet"] = "Rues (Esri)",
        ["MapSatellite"] = "Satellite (Esri)",
        ["MapAllRegions"] = "Toutes les régions ▾",
        ["MapAllRegionsOff"] = "Toutes les régions (Inactif) ▾",
        ["MapAllRegionsOn"] = "Toutes les régions (Actif) ▾",
        ["MapCrossedRegions"] = "Régions traversées (tracé)",
        ["MapClickToLoad"] = "Cliquer pour charger les régions...",
        ["MapLoadingRegions"] = "Chargement des régions...",
        ["MapNoRegions"] = "Aucun fichier de régions configuré.",
        ["MapTrackStart"] = "Départ du tracé"
    };
}