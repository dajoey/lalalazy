using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ECommons.ExcelServices;
using LazyCrafter.Core;
using Lumina.Excel.Sheets;

namespace LazyCrafter.Adapters.Dispatch;

/// <summary>
/// The optional teleport to the nearest city before a cart run starts crafting (setting: CraftInNearestCity). Holds
/// the craft queue while the character travels; when no city is reachable the run crafts where it stands, as it does
/// with the setting off. The decisions are in <see cref="CraftTripPolicy"/>. Framework thread only.
/// </summary>
public sealed class CraftTrip(LifestreamDispatch lifestream, IAetheryteList aetherytes, IDataManager data,
    IClientState clientState, ICondition condition, ClientReadiness readiness, IPluginLog log, Action<string> say)
{
    private int _tries;
    private DateTime _lastTry;
    private DateTime? _arrivedAt;
    private bool _travelled;
    private bool _promptSaid;
    private bool _over;

    /// <summary>A new wave may have led back into the field, so it gets its own trip.</summary>
    public void Reset()
    {
        _tries = 0;
        _arrivedAt = null;
        _travelled = false;
        _promptSaid = false;
        _over = false;
    }

    /// <summary><c>true</c> while crafting has to wait for the trip.</summary>
    public bool Hold()
    {
        if (_over) return false;
        var now = DateTime.UtcNow;
        var inField = UseOf(clientState.TerritoryType) == TerritoryIntendedUseEnum.Open_World;
        var zoning = condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51];
        if (inField || zoning) _arrivedAt = null;
        else _arrivedAt ??= now;
        var casting = condition[ConditionFlag.Casting];
        var blockedBy = inField && !zoning ? readiness.BusyBecause() : null;
        var pending = casting || blockedBy is not null;
        if (pending) _lastTry = now;   // the retry clock starts when the prompt is answered or the cast ends
        if (inField && casting || zoning) _travelled = true;
        if (blockedBy is not null && !_promptSaid)
        {
            _promptSaid = true;
            say($"waiting to travel - {blockedBy} is open. Answer or close it to continue.");
        }

        switch (CraftTripPolicy.Next(inField, zoning, pending, _travelled, _tries, now - _lastTry, now - (_arrivedAt ?? now)))
        {
            case CraftTripPolicy.Step.Wait:
                return true;
            case CraftTripPolicy.Step.Teleport:
                return Teleport(now);
            case CraftTripPolicy.Step.GiveUp:
                say("could not reach a city - crafting here instead.");
                break;
        }
        _over = true;
        return false;
    }

    private bool Teleport(DateTime now)
    {
        var cities = aetherytes.Where(a => UseOf(a.TerritoryId) == TerritoryIntendedUseEnum.City_Area)
            .Select(a => new CraftTripPolicy.City(a.AetheryteId, a.TerritoryId, a.GilCost));
        if (CraftTripPolicy.Nearest(cities) is not { } city)
        {
            say("no attuned city to craft in - crafting here instead.");
            _over = true;
            return false;
        }
        _tries++;
        _lastTry = now;
        var name = data.GetExcelSheet<TerritoryType>().GetRowOrDefault(city.TerritoryId)?.PlaceName.ValueNullable?.Name.ExtractText() ?? "the nearest city";
        var refused = lifestream.TeleportTo(city.AetheryteId);
        if (refused is null)
        {
            if (_tries == 1) say($"heading to {name} to craft ({city.GilCost:N0} gil).");
        }
        else
            log.Information("craft trip to {City} (aetheryte {Id}) refused, try {Try}: {Why}", name, city.AetheryteId, _tries, refused);
        return true;
    }

    private TerritoryIntendedUseEnum? UseOf(uint territoryId) =>
        data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId) is { } t ? (TerritoryIntendedUseEnum)t.TerritoryIntendedUse.RowId : null;
}
