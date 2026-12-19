namespace AICAST.Core.Navigation;

public static class ModuleCatalog
{
    public static IReadOnlyList<ApplicationModule> All { get; } =
    [
        new("dashboard", "Dashboard", "Operational overview and system readiness.", 1),
        new("media", "Media Manager", "Import, inspect, organise, and validate media.", 2),
        new("playlists", "Playlist Manager", "Build and manage ordered playback lists.", 3),
        new("run-orders", "Run Order Manager", "Import and validate event run orders.", 4),
        new("templates", "Template Designer", "Create reusable event and sponsor graphics.", 5),
        new("scheduler", "Scheduler", "Plan deterministic, time-based playback.", 6),
        new("playout", "Live Playout", "Control preview and program playback.", 7),
        new("screens", "Screen Manager", "Configure displays and output assignments.", 8),
        new("layers", "Layer Manager", "Compose and control visual content layers.", 9),
        new("preview", "Preview Monitor", "Review media, templates, and screen layouts.", 9),
        new("outputs", "Output Manager", "Manage independent display output profiles.", 8),
        new("reports", "Reports", "Review playback history and export reports.", 10),
        new("settings", "Settings", "Configure the application and operational defaults.", 1)
    ];
}
