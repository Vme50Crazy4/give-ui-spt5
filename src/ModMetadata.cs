using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

namespace GiveUI;

/// <summary>
/// SPT 5 discovers exactly one IModMetadata implementation per mod assembly.
/// Implementing IModBlazorMetadata as well asks the SPT web host to link our wwwroot
/// and show a card on the landing page.
/// </summary>
public record ModMetadata : IModMetadata, IModBlazorMetadata
{
    public string ModGuid { get; init; } = "give-ui";
    public string Name { get; init; } = "Give UI";
    public string Author { get; init; } = "angel-git (SPT 5 port)";
    public List<string>? Contributors { get; init; } = [];
    public SemanticVersioning.Version Version { get; init; } = new("1.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/angel-git/give-ui";
    public bool HasPrepatcher { get; init; }
    public string License { get; init; } = "MIT";

    public string? WWWRootUrl { get; init; } = "GiveUI";
    public string? HomePage { get; init; } = "/GiveUI/index.html";
    public string? HomePageDescription { get; init; } = "Give UI - give yourself any item";
}
