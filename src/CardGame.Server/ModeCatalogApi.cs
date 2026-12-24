using CardGame.Core;
using CardGame.Lan;

namespace CardGame.Server;

internal static class ModeCatalogApi
{
    internal static void MapModeCatalog(this WebApplication app)
    {
        app.MapGet("/api/modes/{id}/generals", (string id) =>
        {
            var mode = LanContent.GetMode(id);
            var content = LanContent.ForMode(mode);
            return (content.Modes[mode.ContentModeId].GeneralPoolIds ?? []).Distinct(StringComparer.Ordinal)
                .Select(general => LanActions.DescribeGeneral(content, general)).ToArray();
        });
        app.MapGet("/api/modes/{id}/cards", (string id, string? deckId) =>
        {
            var mode = LanContent.GetMode(id);
            return LanContent.CardKinds(mode, deckId).Select(CardCatalog.Get).Select(card => new
                {
                    card.Kind, card.DisplayName, card.CategoryName, card.Description
                }).ToArray();
        });
    }
}
