using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace LazyHunt.Core;

/// <summary>
///     Reads A-rank marks out of Sonar's relay-state collections by reflection (names in
///     <see cref="SonarContract" />). No Dalamud: the offline harness runs it against real Sonar objects
///     built from the shipped Sonar.dll, so every lookup and value read here is exercised before release.
/// </summary>
public sealed class SonarStateReader
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly PropertyInfo _trackerData;
    private readonly PropertyInfo _dataStates;
    private readonly PropertyInfo _stateKey;
    private readonly PropertyInfo _stateId;
    private readonly PropertyInfo _stateWorld;
    private readonly PropertyInfo _stateZone;
    private readonly PropertyInfo _stateInstance;
    private readonly PropertyInfo _stateLastSeenAgo;
    private readonly PropertyInfo _stateRelay;
    private readonly PropertyInfo _stateInfo;
    private readonly Type _huntRelayType;
    private readonly PropertyInfo _hpPercent;
    private readonly MethodInfo _isAlive;
    private readonly PropertyInfo _coords;
    private readonly FieldInfo _x, _y, _z;
    private readonly Type _huntRowType;
    private readonly PropertyInfo _rank;
    private readonly PropertyInfo _expansion;
    private readonly Dictionary<Type, PropertyInfo> _pairValue = new();

    private SonarStateReader(PropertyInfo trackerData, PropertyInfo dataStates, PropertyInfo stateKey, PropertyInfo stateId,
        PropertyInfo stateWorld, PropertyInfo stateZone, PropertyInfo stateInstance, PropertyInfo stateLastSeenAgo,
        PropertyInfo stateRelay, PropertyInfo stateInfo, Type huntRelayType, PropertyInfo hpPercent, MethodInfo isAlive,
        PropertyInfo coords, FieldInfo x, FieldInfo y, FieldInfo z, Type huntRowType, PropertyInfo rank, PropertyInfo expansion)
    {
        _trackerData = trackerData;
        _dataStates = dataStates;
        _stateKey = stateKey;
        _stateId = stateId;
        _stateWorld = stateWorld;
        _stateZone = stateZone;
        _stateInstance = stateInstance;
        _stateLastSeenAgo = stateLastSeenAgo;
        _stateRelay = stateRelay;
        _stateInfo = stateInfo;
        _huntRelayType = huntRelayType;
        _hpPercent = hpPercent;
        _isAlive = isAlive;
        _coords = coords;
        _x = x;
        _y = y;
        _z = z;
        _huntRowType = huntRowType;
        _rank = rank;
        _expansion = expansion;
    }

    /// <summary>Resolves every handle from Sonar.dll. Returns null and names the first missing piece when Sonar changed.</summary>
    public static SonarStateReader? Bind(Assembly sonar, out string missing)
    {
        var miss = "";

        Type? T(string name)
        {
            var t = sonar.GetType(name);
            if (t == null && miss.Length == 0)
                miss = name;
            return t;
        }

        PropertyInfo? P(Type? t, string name)
        {
            // DeclaredOnly on the named type: RelayState<T> re-declares Relay with the generic type,
            // so asking a runtime type for "Relay" would be ambiguous.
            var p = t?.GetProperty(name, Any | BindingFlags.DeclaredOnly);
            if (p == null && miss.Length == 0)
                miss = $"{t?.FullName ?? "?"}.{name}";
            return p;
        }

        FieldInfo? F(Type? t, string name)
        {
            var f = t?.GetField(name, Any);
            if (f == null && miss.Length == 0)
                miss = $"{t?.FullName ?? "?"}.{name}";
            return f;
        }

        var tracker = T(SonarContract.TrackerType);
        var data = T(SonarContract.DataType);
        var state = T(SonarContract.StateType);
        var relay = T(SonarContract.HuntRelayType);
        var pos = T(SonarContract.PositionType);
        var vec = T(SonarContract.VectorType);
        var row = T(SonarContract.HuntRowType);

        var trackerData = P(tracker, SonarContract.TrackerData);
        var dataStates = P(data, SonarContract.DataStates);
        var key = P(state, SonarContract.StateKey);
        var id = P(state, SonarContract.StateId);
        var world = P(state, SonarContract.StateWorld);
        var zone = P(state, SonarContract.StateZone);
        var inst = P(state, SonarContract.StateInstance);
        var seen = P(state, SonarContract.StateLastSeenAgo);
        var relayProp = P(state, SonarContract.StateRelay);
        var info = P(state, SonarContract.StateInfo);
        var hp = P(relay, SonarContract.HuntRelayHpPercent);
        var isAlive = relay?.GetMethod(SonarContract.HuntRelayIsAlive, Any, null, Type.EmptyTypes, null);
        if (isAlive == null && miss.Length == 0)
            miss = $"{SonarContract.HuntRelayType}.{SonarContract.HuntRelayIsAlive}()";
        var coords = P(pos, SonarContract.PositionCoords);
        var x = F(vec, "X");
        var y = F(vec, "Y");
        var z = F(vec, "Z");
        var rank = P(row, SonarContract.HuntRowRank);
        var expansion = P(row, SonarContract.HuntRowExpansion);

        missing = miss;
        if (miss.Length != 0)
            return null;
        return new SonarStateReader(trackerData!, dataStates!, key!, id!, world!, zone!, inst!, seen!, relayProp!, info!,
            relay!, hp!, isAlive!, coords!, x!, y!, z!, row!, rank!, expansion!);
    }

    /// <summary>A tracker's or view's Data object (IRelayTracker.Data).</summary>
    public object? DataOf(object? tracker) => tracker == null ? null : _trackerData.GetValue(tracker);

    /// <summary>
    ///     A ranks in <paramref name="allData" />, each flagged with whether it is also in
    ///     <paramref name="sonarData" /> (Sonar's own report settings).
    /// </summary>
    public List<HuntMark> Read(object? sonarData, object? allData)
    {
        var sonarKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in States(sonarData))
        {
            if (_stateKey.GetValue(state) is string k)
                sonarKeys.Add(k);
        }

        var marks = new List<HuntMark>();
        foreach (var state in States(allData))
        {
            var info = _stateInfo.GetValue(state);
            if (info == null || !_huntRowType.IsInstanceOfType(info))
                continue;
            if (Convert.ToInt32(_rank.GetValue(info)) != SonarContract.RankA)
                continue;

            var relay = _stateRelay.GetValue(state);
            if (relay == null || !_huntRelayType.IsInstanceOfType(relay))
                continue;

            var key = (string)_stateKey.GetValue(state)!;
            var coords = _coords.GetValue(relay)!;
            marks.Add(new HuntMark
            {
                Key = key,
                NameId = Convert.ToUInt32(_stateId.GetValue(state)),
                Expansion = Convert.ToInt32(_expansion.GetValue(info)),
                WorldId = Convert.ToUInt32(_stateWorld.GetValue(state)),
                TerritoryId = Convert.ToUInt32(_stateZone.GetValue(state)),
                Instance = Convert.ToUInt32(_stateInstance.GetValue(state)),
                Position = SonarContract.ToGame(
                    Convert.ToSingle(_x.GetValue(coords)),
                    Convert.ToSingle(_y.GetValue(coords)),
                    Convert.ToSingle(_z.GetValue(coords))),
                HpPercent = Convert.ToSingle(_hpPercent.GetValue(relay)),
                Alive = (bool)_isAlive.Invoke(relay, null)!,
                LastSeenAgoSeconds = Convert.ToDouble(_stateLastSeenAgo.GetValue(state)) / 1000.0,
                SonarAllows = sonarKeys.Contains(key),
            });
        }
        return marks;
    }

    /// <summary>Values of a Data.States dictionary, read through Sonar's non-generic interface.</summary>
    private IEnumerable<object> States(object? data)
    {
        if (data == null || _dataStates.GetValue(data) is not IEnumerable dict)
            yield break;
        foreach (var pair in dict)
        {
            if (pair == null)
                continue;
            var value = pair is DictionaryEntry de ? de.Value : PairValue(pair.GetType()).GetValue(pair);
            if (value != null)
                yield return value;
        }
    }

    private PropertyInfo PairValue(Type pairType)
    {
        if (!_pairValue.TryGetValue(pairType, out var p))
        {
            p = pairType.GetProperty("Value") ?? throw new InvalidCastException($"{pairType.Name} has no Value");
            _pairValue[pairType] = p;
        }
        return p;
    }
}
