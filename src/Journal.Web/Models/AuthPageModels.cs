namespace Journal.Web.Models;

public sealed record AuthBrandPanelModel(
    string Eyebrow,
    string Heading,
    string Description,
    string ImageUrl,
    string ImageAlt);

public sealed record AuthStatusPageModel(
    string Eyebrow,
    string Title,
    string Description,
    string Icon,
    string StatusClass,
    string PreviewNotice,
    IReadOnlyList<AuthStatusAction> Actions);

public sealed record AuthStatusAction(
    string Label,
    string? Href,
    bool IsPrimary = false,
    string? PreviewMessage = null);
