namespace AICAST.Core.Navigation;

public sealed record ApplicationModule(
    string Id,
    string Name,
    string Description,
    int Phase);
