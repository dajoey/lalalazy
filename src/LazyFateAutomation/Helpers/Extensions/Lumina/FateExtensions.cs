using Lumina.Excel.Sheets;
using System.Collections.Generic;
using System.Linq;

namespace LazyFateAutomation.Helpers.Extensions;

public static class FateExtensions {
    extension(Fate fate) {
        public bool HasFollowUp => fate.GetFollowUpIds().Count > 0;

        public IReadOnlyList<uint> GetFollowUpIds() {
            if (FateChainLogic.KnownFollowUps.TryGetValue(fate.RowId, out var known))
                return known;

            if (fate.RowId <= FateChainLogic.CuratedMaxFateRowId || fate.Location == 0)
                return [];

            var sheet = Svc.Data.GetSheet<Fate>();
            var candidates = sheet
                .Where(row => row.RowId > fate.RowId && row.Location == fate.Location)
                .Select(row => new FateChainLogic.FateSheetCandidate(
                    row.RowId,
                    row.Location,
                    row.Rule,
                    row.FATEChain,
                    row.SpecialFate,
                    row.AdventEvent,
                    row.MoonFaireEvent));
            return FateChainLogic.GetExpectedFollowUpIds(fate.RowId, fate.Location, candidates);
        }

        public Fate? GetFollowUp() {
            var ids = fate.GetFollowUpIds();
            if (ids.Count == 0)
                return null;
            var sheet = Svc.Data.GetSheet<Fate>();
            return sheet.TryGetRow(ids[0], out var next) ? next : null;
        }
    }
}
