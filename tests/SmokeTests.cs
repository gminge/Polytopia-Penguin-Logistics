using BepInEx.Logging;
using HarmonyLib;
using Polytopia.Data;
using PolytopiaBackendBase.Common;
using PolytopiaBackendBase.Game;

// Optional, separate test mod. Run on a private in-memory board, never a player's match.
public static class SmokeTests
{
    private static ManualLogSource log = null!;
    private static bool done;

    public static void Load(ManualLogSource logger)
    {
        log = logger;
        Harmony.CreateAndPatchAll(typeof(SmokeTests));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PolytopiaDataManager), nameof(PolytopiaDataManager.LoadGameLogicData))]
    private static void Test(GameLogicData __result)
    {
        if (done || __result == null) return;
        done = true;
        try
        {
            Run(__result);
            log.LogMessage("ALL PASSED");
        }
        catch (Exception e) { log.LogError(e); }
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("FAILED " + name);
        log.LogMessage("OK " + name);
    }

    private static void Run(GameLogicData gld)
    {
        var tribe = EnumCache<TribeType>.GetType("pllogistics");
        var data = gld.GetTribeData(tribe);
        Check(data.unitOverrides.Count == 9 && data.startingUnit.type == EnumCache<UnitData.Type>.GetType("pltexas"),
            "nine overrides, starts with Texas");
        foreach (var (stock, id) in new[] { (UnitData.Type.Swordsman, "plbison"), (UnitData.Type.Giant, "plemperor") })
        {
            var original = gld.GetUnitData(stock);
            var replacement = gld.GetOverride(original, data);
            Check(replacement.type == EnumCache<UnitData.Type>.GetType(id) &&
                  replacement.health == original.health && replacement.attack == original.attack &&
                  replacement.defence == original.defence && replacement.cost == original.cost &&
                  replacement.range == original.range && replacement.movement == original.movement &&
                  replacement.weapon == original.weapon && replacement.hidden == original.hidden &&
                  replacement.unitAbilities.Count == original.unitAbilities.Count &&
                  original.unitAbilities.ToArray().All(a => replacement.HasAbility(a)), id + " matches " + stock);
        }
        var settings = new GameSettings();
        settings.ApplyGameTypeDefaults(GameType.SinglePlayer, GameMode.Domination);
        settings.preventSaveToDisc = true;
        settings.OpponentCount = 1;
        settings.MapSize = 11;
        var player = new PlayerState { Id = 1, tribe = tribe, hasChosenTribe = true, UserName = "Player" };
        var enemy = new PlayerState { Id = 2, tribe = TribeType.Imperius, hasChosenTribe = true, UserName = "Enemy" };
        var map = new MapData(7, 7);
        var state = new GameState
        {
            Version = VersionManager.GameVersion, Settings = settings, mockedGameLogicData = gld,
            Map = map, Seed = 371, CurrentPlayerIndex = 1, CurrentTurn = 4, CurrentState = GameState.State.Started
        };
        state.PlayerStates.Add(new PlayerState { Id = 0, UserName = "Nature", tribe = TribeType.Nature });
        state.PlayerStates.Add(player);
        state.PlayerStates.Add(enemy);
        foreach (var p in state.PlayerStates)
            p.AccountId = new Il2CppSystem.Nullable<Il2CppSystem.Guid>(Il2CppSystem.Guid.NewGuid());
        for (int i = 0; i < 49; i++)
        {
            var tile = new TileData { coordinates = new WorldCoordinates(i % 7, i / 7), terrain = TerrainData.Type.Field };
            map.Tiles[i] = tile;
            tile.SetExplored(player.Id, true);
            tile.SetExplored(enemy.Id, true);
        }

        UnitState Spawn(string id, int x, int y, PlayerState? owner = null)
        {
            var pos = new WorldCoordinates(x, y);
            var unitData = gld.GetUnitData(EnumCache<UnitData.Type>.GetType(id));
            var u = UnitState.Create(state, (owner ?? player).Id, 1, unitData, pos, pos);
            u.id = state.GetNextUnitId();
            map.GetTile(pos).SetUnit(u);
            u.moved = u.attacked = false;
            return u;
        }

        void Resolve()
        {
            while (state.ActionStack.Count > 0)
            {
                int i = state.ActionStack.Count - 1;
                var act = state.ActionStack[i];
                state.ActionStack.RemoveAt(i);
                act.Execute(state);
                act.CommitSubActionsToStack(state.ActionStack);
            }
        }

        BoostCommand Cast(UnitState u)
        {
            var command = new BoostCommand(u.owner, u.coordinates);
            var name = EnumCache<UnitData.Type>.GetName(u.type);
            Check(command.IsValid(state, out _), "cast " + name);
            command.Execute(state);
            // The client refreshes the caster when this final action resolves.
            Check(state.ActionStack[0].TryCast<EndCommandAction>()?.commandType == CommandType.Boost,
                "skill refresh event " + name);
            Resolve();
            Check(u.moved && u.attacked, "spent after skill " + name);
            return command;
        }

        var texas = Spawn("pltexas", 3, 3);
        var target = Spawn("warrior", 4, 4, enemy);
        int balance = player.Currency;
        Check(!new BoostCommand(enemy.Id, texas.coordinates).IsValid(state, out _), "wrong owner");
        texas.createdTurn = 3;
        Check(!new BoostCommand(player.Id, texas.coordinates).IsValid(state, out _), "initial cooldown");
        texas.createdTurn = 1;
        var burst = Cast(texas);
        Check(target.health == 80 && player.Currency == balance + 1 && texas.moved && texas.attacked, "Sword Rain");
        texas.moved = texas.attacked = false;
        Check(!burst.IsValid(state, out _), "cannot cast twice");

        var sora = Spawn("plsora", 2, 2);
        var ally = Spawn("defender", 1, 1);
        void RefreshBoard() => new EndCommandAction(player.Id, CommandType.Boost).Execute(state);
        RefreshBoard();
        Check(ally.health == 170 && ally.GetMaxHealth(state) == 170 && ally.GetAttack(state) == 150, "Inspire");
        Check(!sora.moved && !sora.attacked && !new BoostCommand(player.Id, sora.coordinates).IsValid(state, out _),
            "Inspire is passive and leaves Sora's action available");
        RefreshBoard();
        Check(ally.health == 170 && ally.GetAttack(state) == 150, "no stacking");
        var bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var copy)
              && copy.Map.GetTile(texas.coordinates).unit.HasEffect((UnitEffect)202)
              && copy.Map.GetTile(ally.coordinates).unit.GetAttack(copy) == 150, "save and restore");

        var mostima = Spawn("plmostima", 4, 5);
        var rider = Spawn("rider", 6, 5, enemy);
        var outside = Spawn("rider", 5, 3, enemy);
        Cast(mostima);
        Check(rider.GetMovement(state) == 1 && outside.health == 100 && target.health == 60, "Stasis");
        mostima.moved = mostima.attacked = false;
        new AttackCommand(player.Id, mostima, target.coordinates).Execute(state);
        Resolve();
        Check(outside.health == 50 && target.health == 0, "melee splash");

        var hidden = Spawn("warrior", 5, 1, enemy);
        map.GetTile(hidden.coordinates).SetExplored(player.Id, false);
        var sniper = Spawn("pllemuen", 0, 0);
        Cast(sniper);
        Check(rider.health == 0 && outside.health == 0 && hidden.health == 100, "two shots, fog");
        var giant = Spawn("giant", 5, 6, enemy);
        Cast(Spawn("pllemuen", 0, 6));
        Check(giant.health == 210, "two hits on surviving target");
        new StartTurnAction(player.Id).Execute(state);
        Check(!burst.IsValid(state, out _), "one turn remaining");
        new StartTurnAction(player.Id).Execute(state);
        Check(burst.IsValid(state, out _), "ready again");
        new StartTurnAction(player.Id).Execute(state);
        Check(burst.IsValid(state, out _), "ready skill retained");

        var port = map.GetTile(new WorldCoordinates(6, 0));
        foreach (string id in new[] { "pltexas", "pllappland", "plcroissant", "plexusiai",
                                      "pllemuen", "plmostima", "plsora", "plbison", "plemperor" })
        {
            var passenger = Spawn(id, 6, 0);
            port.terrain = TerrainData.Type.Water;
            new EmbarkAction(player.Id, port.coordinates).Execute(state);
            Resolve();
            var expected = id == "plemperor" ? UnitData.Type.Juggernaut : UnitData.Type.Transportship;
            Check(port.unit.type == expected && port.unit.passengerUnit?.type == passenger.type &&
                  port.unit.health == passenger.health, id + " boards " + expected);
            port.terrain = TerrainData.Type.Field;
            new DisembarkAction(player.Id, port.coordinates).Execute(state);
            Resolve();
            Check(port.unit.type == passenger.type && port.unit.health == passenger.health, id + " lands");
        }

        var third = new PlayerState { Id = 3, tribe = TribeType.Bardur, hasChosenTribe = true, UserName = "Third",
            AccountId = new Il2CppSystem.Nullable<Il2CppSystem.Guid>(Il2CppSystem.Guid.NewGuid()) };
        state.PlayerStates.Add(third);
        settings.OpponentCount = 2;
        foreach (var who in new[] { player, enemy, third })
        {
            who.availableTech.Add(TechData.Type.Basic);
            who.cities = 1;
            who.startTile = new WorldCoordinates(who.Id * 2, 0);
            var capital = map.GetTile(who.startTile);
            capital.capitalOf = capital.owner = who.Id;
            capital.improvement = new ImprovementState
                { type = ImprovementData.Type.City, owner = who.Id, founder = who.Id, level = 1, name = "Test" };
        }
        foreach (var tile in map.Tiles)
        {
            tile.SetUnit(null);
            tile.SetExplored(player.Id, true);
            tile.SetExplored(third.Id, true);
        }
        state.CurrentPlayerIndex = player.Id;
        var lap = Spawn("pllappland", 1, 3);
        var guard = Spawn("defender", 4, 3, enemy);
        var protectedUnit = Spawn("warrior", 4, 4);
        var otherUnit = Spawn("warrior", 5, 3, third);
        var twoSteps = new WorldCoordinates(1, 1);
        Check(lap.GetMovement(state) == 1 && lap.GetRange(state) == 2 &&
              !new MoveCommand(player.Id, lap, twoSteps).IsValid(state, out _), "Lappland initial step and range");
        var move = new MoveCommand(player.Id, lap, new WorldCoordinates(2, 3));
        Check(move.IsValid(state, out var error), "Lappland first move " + error);
        move.Execute(state);
        Resolve();
        var slash = new AttackCommand(player.Id, lap, guard.coordinates);
        Check(slash.IsValid(state, out _) && lap.GetMovement(state) == 1, "Lappland dash at range two");
        slash.Execute(state);
        Resolve();
        Check(guard.health < 150 && guard.HasEffect((UnitEffect)206) && lap.GetMovement(state) == 2,
            "Lappland silence and escape");
        var escape = new MoveCommand(player.Id, lap, twoSteps);
        Check(escape.IsValid(state, out var reason), "Lappland second move " + reason);
        escape.Execute(state);
        Resolve();
        Check(lap.coordinates == twoSteps && !lap.CanMove(), "one two-tile escape");
        state.CurrentPlayerIndex = enemy.Id;
        var blocked = new AttackCommand(enemy.Id, guard, protectedUnit.coordinates);
        var allowed = new AttackCommand(enemy.Id, guard, otherUnit.coordinates);
        Check(!blocked.IsValid(state, out _) && allowed.IsValid(state, out _), "silence is faction-specific");
        var options = guard.GetAttackOptions(state, 1, false);
        Check(!options.Contains(protectedUnit.coordinates) && options.Contains(otherUnit.coordinates) &&
              !guard.HasAttackOption(protectedUnit.coordinates, gld.GetUnitData(guard.type), state),
            "silence filters target selection");
        Check(new MoveCommand(enemy.Id, guard, new WorldCoordinates(4, 2)).IsValid(state, out _),
            "silence allows movement");
        Check(!BattleHelpers.CanDefenderRetaliate(state, protectedUnit, guard) &&
              BattleHelpers.CanDefenderRetaliate(state, otherUnit, guard), "retaliation checks owner");
        bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var saved) &&
              !blocked.IsValid(saved, out _) && allowed.IsValid(saved, out _), "silence survives save and load");
        var shore = map.GetTile(guard.coordinates);
        shore.terrain = TerrainData.Type.Water;
        new EmbarkAction(enemy.Id, shore.coordinates).Execute(state);
        Resolve();
        Check(shore.unit.passengerUnit.HasEffect((UnitEffect)206), "silence follows boarding");
        shore.terrain = TerrainData.Type.Field;
        new DisembarkAction(enemy.Id, shore.coordinates).Execute(state);
        Resolve();
        guard = shore.unit;
        guard.moved = guard.attacked = false;
        Check(guard.HasEffect((UnitEffect)206), "silence follows landing");
        state.CurrentPlayerIndex = player.Id;
        new EndTurnAction(player.Id).Execute(state);
        Check(guard.HasEffect((UnitEffect)206), "silence survives attacker's turn");
        state.CurrentPlayerIndex = enemy.Id;
        new EndTurnAction(enemy.Id).Execute(state);
        state.CurrentPlayerIndex = enemy.Id;
        guard.moved = guard.attacked = false;
        Check(!guard.HasEffect((UnitEffect)206) && new AttackCommand(enemy.Id, guard, protectedUnit.coordinates)
            .IsValid(state, out _), "silence ends on target's turn");

        state.ActionStack.Clear();
        state.CurrentPlayerIndex = player.Id;
        var close = Spawn("pllappland", 3, 3);
        var sword = new AttackCommand(player.Id, close, guard.coordinates);
        Check(sword.IsValid(state, out var errorClose), "adjacent Lappland attack " + errorClose);
        // The stock preview uses -1 when no return hit can occur.
        Check(BattleHelpers.GetBattleResults(state, close, guard, true, false).retaliationDamage == -1,
            "Lappland preview includes immediate silence");
        sword.Execute(state);
        Resolve();
        Check(close.health == 100 && guard.HasEffect((UnitEffect)206), "silence blocks immediate retaliation");
        new AttackAction(enemy.Id, guard.coordinates, protectedUnit.coordinates, 30, false,
            AttackAction.AnimationType.Splash, 0).Execute(state);
        Check(protectedUnit.health == 100, "silence blocks incidental splash");
        guard.moved = guard.attacked = false;
        map.GetTile(otherUnit.coordinates).SetUnit(null);
        Check(!guard.CanAttackAnything(1, state), "no targets when only Penguin units are in range");
        // Run a complete round. Starting a turn alone omits the end-turn unit reset.
        void NextRound()
        {
            foreach (var who in new[] { player, enemy, third })
            {
                state.CurrentPlayerIndex = who.Id;
                new EndTurnCommand(who.Id).Execute(state);
                Resolve();
            }
            state.CurrentPlayerIndex = player.Id;
        }
        NextRound();
        Check(!close.attacked && close.GetMovement(state) == 1 && lap.GetMovement(state) == 1,
            $"next turn resets escape speed ({close.attacked}, {close.GetMovement(state)}, {lap.GetMovement(state)})");

        foreach (var t in map.Tiles) t.SetUnit(null);
        var ex = Spawn("plexusiai", 2, 3);
        var exData = gld.GetUnitData(ex.type);
        Check(ex.GetAttack(state) == 100 && ex.GetRange(state) == 3 && exData.GetSightRange() == 3 &&
              exData.HasAbility(UnitAbility.Type.DoubleAttack), "Exusiai ATK 1, range 3, sight 3 and double attack");
        var archer = gld.GetUnitData(UnitData.Type.Archer);
        Check(archer.attack == 20 && archer.range == 2 && archer.GetSightRange() == 1 &&
              !archer.HasAbility(UnitAbility.Type.DoubleAttack), "stock archer unchanged");
        ex.createdTurn = (ushort)state.CurrentTurn;
        NextRound();
        BoostCommand Overload() => new(player.Id, ex.coordinates);
        Check(ex.HasEffect(UnitEffect.DoubleReady) && !Overload().IsValid(state, out _),
            "double attack ready before initial Overload charge");
        var east = Spawn("giant", 6, 3, enemy);
        var south = Spawn("giant", 3, 6, enemy);
        AttackCommand Aim(UnitState foe) => new(player.Id, ex, foe.coordinates);
        int Fire(UnitState foe)
        {
            var command = Aim(foe);
            Check(command.IsValid(state, out _), "can shoot " + foe.coordinates);
            command.Execute(state);
            int hits = 0;
            foreach (var action in state.ActionStack)
            {
                var hit = action.TryCast<AttackAction>();
                if (hit != null && hit.Origin == ex.coordinates && hit.Target == foe.coordinates) hits++;
            }
            Resolve();
            return hits;
        }
        Check(!Aim(east).IsValid(state, out _), "cannot shoot four tiles away");
        map.GetTile(east.coordinates).SetExplored(player.Id, false);
        var dash = new MoveCommand(player.Id, ex, new WorldCoordinates(3, 3));
        Check(dash.IsValid(state, out _), "Exusiai may move before shooting");
        dash.Execute(state);
        Resolve();
        Check(map.GetTile(east.coordinates).GetExplored(player.Id), "movement reveals tiles three steps away");
        Check(Fire(east) == 1 && !ex.attacked && ex.moved &&
              Fire(south) == 1 && ex.attacked && !Aim(east).IsValid(state, out _),
            "two separate normal attacks after moving, no third");
        NextRound();
        Check(Overload().IsValid(state, out _), "Overload ready after two turns");
        NextRound();
        var over = Overload();
        Check(over.IsValid(state, out _), "Overload can be saved for later");
        over.Execute(state);
        Resolve();
        Check(!ex.moved && !ex.attacked && !over.IsValid(state, out _) && ex.HasEffect((UnitEffect)207),
            "activating Overload spends no move or attack, no stacking");
        ushort eastHp = east.health, southHp = south.health;
        Check(Fire(east) == 2 && east.health < eastHp && !ex.attacked, "first enhanced attack fires two shots");
        bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var loaded) &&
              loaded.Map.GetTile(ex.coordinates).unit.HasEffect((UnitEffect)207) &&
              !loaded.Map.GetTile(ex.coordinates).unit.HasEffect(UnitEffect.DoubleReady) &&
              Aim(south).IsValid(loaded, out _), "save between bursts retains only the second attack");
        Check(Fire(south) == 2 && south.health < southHp && !Aim(east).IsValid(state, out _),
            "second enhanced attack can switch targets, four shots total");
        NextRound();
        Check(!ex.HasEffect((UnitEffect)207) && !Overload().IsValid(state, out _) &&
              ex.HasEffect((UnitEffect)201), "Overload expires, one turn to recharge");
        NextRound();
        Check(Overload().IsValid(state, out _), "Overload recharged after two turns");
        Check(Fire(east) == 1 && !Overload().IsValid(state, out _), "cannot activate mid-volley");
        NextRound();
        east.health = 10;
        over = Overload();
        over.Execute(state);
        Resolve();
        Check(Fire(east) == 1 && east.health == 0 && !ex.attacked, "stop overkill, retain second target choice");
        var adjacent = Spawn("warrior", 4, 3, enemy);
        ex.health = 10;
        Check(Fire(adjacent) == 1 && ex.health == 0, "lethal retaliation stops the extra shot");

        foreach (var t in map.Tiles) t.SetUnit(null);
        var ice = map.GetTile(new WorldCoordinates(6, 3));
        ice.terrain = TerrainData.Type.Ice;
        var iceUser = Spawn("archer", 3, 3);
        Check(!iceUser.CanBreakIce(state), "stock archer cannot break distant ice");
        map.GetTile(iceUser.coordinates).SetUnit(null);
        ex = Spawn("plexusiai", 2, 3);
        Check(!ex.CanBreakIce(state), "ice at distance four is out of range");
        map.GetTile(ex.coordinates).SetUnit(null);
        ex = Spawn("plexusiai", 3, 3);
        var iceCommand = new BreakIceCommand(player.Id, ex.coordinates);
        Check(iceCommand.IsValid(state, out _), "ice at distance three enables Break Ice");
        iceCommand.Execute(state);
        Resolve();
        Check(ice.terrain == TerrainData.Type.Water && ex.attacked, "Break Ice reaches distance three and spends action");

        ice.terrain = TerrainData.Type.Field;
        foreach (var t in map.Tiles) t.SetUnit(null);
        var bison = Spawn("plbison", 3, 3);
        bison.createdTurn = (ushort)state.CurrentTurn;
        var protect = new BoostCommand(player.Id, bison.coordinates);
        NextRound();
        Check(!protect.IsValid(state, out _), "Guard still charging after first turn");
        NextRound();
        Check(protect.IsValid(state, out _), "Bison can protect himself alone after two turns");
        var team = new[]
        {
            Spawn("pltexas", 2, 2), Spawn("plcroissant", 3, 2), Spawn("plexusiai", 4, 2),
            Spawn("pllemuen", 2, 3), bison, Spawn("pllappland", 4, 3),
            Spawn("plsora", 2, 4), Spawn("plmostima", 3, 4), Spawn("plemperor", 4, 4)
        };
        var far = Spawn("plbison", 1, 3);
        var attacker = Spawn("warrior", 5, 3, enemy);
        var defence = team.Select(u => u.GetDefence(state)).ToArray();
        int Incoming() => BattleHelpers.GetBattleResults(state, attacker, team[5], true, false).attackDamage;
        int incoming = Incoming();
        Cast(bison);
        Check(team.Select((u, i) => u.GetDefence(state) == defence[i] + 50).All(hit => hit)
              && bison.GetDefence(state) == 350 && team[3].GetDefence(state) == 50,
            "Guard adds 0.5 defence to Bison and all eight adjacent operators");
        Check(far.GetDefence(state) == 300 && gld.GetUnitData(bison.type).defence == 30,
            "Guard leaves distant units and base stats unchanged");
        Check(Incoming() < incoming, $"Guard reduces incoming damage ({incoming} to {Incoming()})");
        Check(team.Where(u => u != bison).All(u => !u.moved && !u.attacked),
            "Guard spends only Bison's action");
        bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var guarded) &&
              guarded.Map.GetTile(bison.coordinates).unit.GetDefence(guarded) == 350 &&
              guarded.Map.GetTile(bison.coordinates).unit.HasEffect((UnitEffect)202) &&
              guarded.Map.GetTile(team[8].coordinates).unit.GetDefence(guarded) == 450,
            "Guard and recharge survive save and load");
        var foe = Spawn("plbison", 2, 2, enemy);
        var recruitWarrior = Spawn("warrior", 3, 2);
        var recruit = Spawn("pltexas", 4, 2);
        NextRound();
        Check(!protect.IsValid(state, out _) && bison.HasEffect((UnitEffect)201),
            "Guard cannot be recast after only one turn");
        NextRound();
        Check(protect.IsValid(state, out _) && bison.GetDefence(state) == 350,
            "Guard recharges after two turns and previous protection persists");
        var dock = map.GetTile(recruit.coordinates);
        dock.terrain = TerrainData.Type.Water;
        new EmbarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        int raftDefence = dock.unit.GetDefence(state);
        Cast(bison);
        Check(foe.GetDefence(state) == 300 && !recruitWarrior.HasEffect((UnitEffect)208),
            "Guard excludes enemy operators and allied non-operators");
        Check(dock.unit.GetDefence(state) == raftDefence + 50 && dock.unit.passengerUnit.HasEffect((UnitEffect)208),
            "Guard reaches a new operator aboard an adjacent raft");
        dock.terrain = TerrainData.Type.Field;
        new DisembarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        Check(dock.unit.GetDefence(state) == 250, "Guard survives landing");
        Check(bison.GetDefence(state) == 350 && team[5].GetDefence(state) == 150,
            "repeated Guard does not stack");
        NextRound();
        NextRound();
        Check(!protect.IsValid(state, out _), "Guard cannot waste a charge on a fully protected group");

        var garrison = Spawn("pllappland", player.startTile.X, player.startTile.Y);
        var secondBison = Spawn("plbison", 1, 1);
        int fortified = garrison.GetDefence(state);
        Cast(secondBison);
        Check(fortified == 150 && garrison.GetDefence(state) == 200,
            "Guard adds a flat 0.5 after city fortification");

        foreach (var t in map.Tiles) t.SetUnit(null);
        sora = Spawn("plsora", 3, 3);
        var ring = new List<UnitState>();
        for (int x = 1; x <= 5; x++)
        for (int y = 1; y <= 5; y++)
            if (x != 3 || y != 3) ring.Add(Spawn("pltexas", x, y));
        RefreshBoard();
        bool Inspired(UnitState u) => u.HasEffect((UnitEffect)205);
        Check(!Inspired(sora) && ring.Count(Inspired) == 12 &&
              ring.All(u => Inspired(u) == (Math.Abs(u.coordinates.X - 3) + Math.Abs(u.coordinates.Y - 3) <= 2)),
            "Sora inspires exactly twelve tiles, excluding herself and distant diagonals");

        foreach (var t in map.Tiles) t.SetUnit(null);
        sora = Spawn("plsora", 3, 3);
        bison = Spawn("plbison", 3, 4);
        var courier = Spawn("pltexas", 4, 4);
        attacker = Spawn("warrior", 4, 3, enemy);
        RefreshBoard();
        Check(!Inspired(attacker) && Inspired(courier) && courier.GetAttack(state) == 150 &&
              courier.health == 110 && bison.health == 170, "Inspire affects friendly units only");
        Cast(bison);
        Check(courier.GetDefence(state) == 250 && courier.GetAttack(state) == 150 &&
              courier.GetMaxHealth(state) == 110, "Inspire and Guard coexist");
        bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var both) &&
              both.Map.GetTile(courier.coordinates).unit.GetAttack(both) == 150 &&
              both.Map.GetTile(courier.coordinates).unit.GetDefence(both) == 250,
            "both bonuses survive a save together");
        state.CurrentPlayerIndex = enemy.Id;
        int expectedHit = BattleHelpers.GetBattleResults(state, attacker, courier, true, false).attackDamage;
        var strike = new AttackCommand(enemy.Id, attacker, courier.coordinates);
        Check(strike.IsValid(state, out _) && courier.GetDefence(state) == 250,
            "preview does not consume Guard");
        strike.Execute(state);
        Resolve();
        int hpAfterHit = 110 - expectedHit;
        Check(courier.health == hpAfterHit && courier.GetDefence(state) == 200 && !courier.HasEffect((UnitEffect)208),
            "first enemy attack uses then consumes Guard");
        Check(Inspired(courier) && courier.GetAttack(state) == 150 && courier.GetMaxHealth(state) == 110 &&
              bison.GetDefence(state) == 350, "taking a hit keeps Inspire and other units' Guard");
        state.CurrentPlayerIndex = player.Id;
        courier.MakeExhauseted(state); // Keep vanilla idle recovery separate from the aura.
        NextRound();
        Check(courier.health == hpAfterHit && Inspired(courier), $"Inspire persists without turn healing ({hpAfterHit} to {courier.health})");

        void Walk(UnitState unit, int x, int y)
        {
            var to = new WorldCoordinates(x, y);
            var step = new MoveCommand(player.Id, unit, to);
            Check(step.IsValid(state, out _), "move to " + to);
            step.Execute(state);
            Resolve();
        }
        Walk(courier, 5, 4);
        Check(!Inspired(courier) && courier.GetMaxHealth(state) == 100 && courier.GetAttack(state) == 100 &&
              courier.health == hpAfterHit - 10, "leaving the aura immediately removes the temporary HP and attack");
        NextRound();
        Walk(courier, 4, 4);
        Check(Inspired(courier) && courier.health == hpAfterHit, "re-entering the aura cannot farm healing");
        Cast(bison);
        Check(courier.GetDefence(state) == 250, "Bison can reapply a spent Guard");
        Walk(sora, 2, 3);
        Check(!Inspired(courier) && courier.GetDefence(state) == 250 && Inspired(bison),
            "Sora moving away removes Inspire without consuming Guard");
        var otherSora = Spawn("plsora", 4, 5);
        RefreshBoard();
        Check(Inspired(courier) && bison.health == 170 && bison.GetMaxHealth(state) == 170,
            "overlapping auras count once");
        new KillUnitAction(enemy.Id, otherSora.coordinates).Execute(state);
        Resolve();
        Check(Inspired(bison) && !Inspired(courier), "losing one Sora preserves the other aura");
        new AttackAction(enemy.Id, attacker.coordinates, courier.coordinates, 10, false,
            AttackAction.AnimationType.Splash, 0).Execute(state);
        Resolve();
        Check(!courier.HasEffect((UnitEffect)208), "enemy splash consumes Guard");

        attacker.AddEffect((UnitEffect)206);
        int bisonHp = bison.health;
        new AttackAction(enemy.Id, attacker.coordinates, bison.coordinates, 10, false,
            AttackAction.AnimationType.Splash, 0).Execute(state);
        Resolve();
        Check(bison.health == bisonHp && bison.GetDefence(state) == 350,
            "a silenced enemy's cancelled attack preserves Guard");
        attacker.RemoveEffect((UnitEffect)206);
        dock = map.GetTile(bison.coordinates);
        dock.terrain = TerrainData.Type.Water;
        new EmbarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        var boat = dock.unit;
        Check(boat.health == 170 && boat.GetMaxHealth(state) == 170 && Inspired(boat)
              && boat.passengerUnit.HasEffect((UnitEffect)208),
            $"boarding keeps both bonuses once ({boat.health}/{boat.GetMaxHealth(state)})");
        new AttackAction(enemy.Id, attacker.coordinates, dock.coordinates, 30, false,
            AttackAction.AnimationType.Normal, 0).Execute(state);
        Resolve();
        Check(boat.health == 140 && Inspired(boat) && !boat.passengerUnit.HasEffect((UnitEffect)208),
            "attacking a boat spends the passenger's Guard only");
        dock.terrain = TerrainData.Type.Field;
        new DisembarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        Check(dock.unit.health == 140 && dock.unit.GetMaxHealth(state) == 170 &&
              dock.unit.GetDefence(state) == 300 && dock.unit.GetAttack(state) == 350,
            "landing preserves damage and Inspire without restoring Guard");

        foreach (var t in map.Tiles) t.SetUnit(null);
        var shield = Spawn("plbison", 4, 3);
        var recipient = Spawn("pllemuen", 3, 3);
        Cast(shield);
        NextRound();
        var shooter = Spawn("plexusiai", 1, 3, enemy);
        shooter.AddEffect((UnitEffect)207);
        shooter.AddEffect(UnitEffect.DoubleReady);
        state.CurrentPlayerIndex = enemy.Id;
        var shots = new AttackCommand(enemy.Id, shooter, recipient.coordinates);
        Check(shots.IsValid(state, out _), "enhanced attack on protected target is legal");
        int protectedHit = BattleHelpers.GetBattleResults(state, shooter, recipient, true, false).attackDamage;
        shots.Execute(state);
        var damages = state.ActionStack.ToArray().Select(a => a.TryCast<AttackAction>())
            .Where(a => a != null && a.Target == recipient.coordinates).Reverse().Select(a => a!.Damage).ToArray();
        Check(damages.Length == 2 && damages[0] == protectedHit && damages[1] > protectedHit &&
              recipient.GetDefence(state) == 50, "Overload consumes Guard in its second-shot calculation only");
        Resolve();
        Check(recipient.health == 100 - damages.Sum() && recipient.GetDefence(state) == 0,
            "only the first shot is protected");

        foreach (var t in map.Tiles) t.SetUnit(null);
        state.CurrentPlayerIndex = player.Id;
        sora = Spawn("plsora", 0, 4);
        courier = Spawn("pltexas", 0, 6);
        bison = Spawn("plbison", 1, 6);
        Cast(bison);
        Check(Inspired(courier) && !Inspired(bison), "aura respects the map edge");
        var foeInMelee = Spawn("warrior", 1, 5, enemy);
        var duel = new AttackCommand(player.Id, courier, foeInMelee.coordinates);
        Check(duel.IsValid(state, out _), "guarded unit may attack");
        duel.Execute(state);
        Resolve();
        Check(courier.health < 110 && Inspired(courier) && courier.GetDefence(state) == 200,
            "enemy retaliation consumes Guard and leaves Inspire");
        courier.health = 10;
        Walk(sora, 0, 3);
        Check(!Inspired(courier) && courier.health == 10, "leaving Inspire never kills a wounded ally");

        foreach (var t in map.Tiles) t.SetUnit(null);
        var croissant = Spawn("plcroissant", 3, 3);
        croissant.createdTurn = (ushort)state.CurrentTurn;
        var raider = Spawn("warrior", 4, 3, enemy);
        void Damage(UnitState victim, int amount, AttackAction.AnimationType animation = AttackAction.AnimationType.Normal)
        {
            var hit = new AttackAction(raider.owner, raider.coordinates, victim.coordinates, amount, false, animation, 0);
            hit.Execute(state);
            hit.CommitSubActionsToStack(state.ActionStack);
            Resolve();
        }
        bool Charging(UnitState u, int turns) => (u.passengerUnit ?? u).HasEffect((UnitEffect)(200 + turns));
        NextRound();
        NextRound();
        Damage(croissant, 10);
        Check(croissant.health == 140 && !Charging(croissant, 3), "Croissant is vulnerable during initial charge");
        NextRound();
        var thirdTurn = Spawn("plcroissant", 3, 4);
        thirdTurn.createdTurn = croissant.createdTurn;
        Damage(thirdTurn, 20);
        Check(thirdTurn.health == 150 && Charging(thirdTurn, 3), "Croissant first blocks on turn three");
        NextRound();
        NextRound();
        int startingHp = croissant.health;
        Damage(croissant, 0);
        raider.AddEffect((UnitEffect)206);
        Damage(croissant, 30, AttackAction.AnimationType.Splash);
        raider.RemoveEffect((UnitEffect)206);
        Check(!Charging(croissant, 3) && croissant.health == startingHp,
            "zero damage and cancelled splash leave the shield ready");
        Damage(croissant, 50, AttackAction.AnimationType.Splash);
        Check(croissant.health == startingHp && Charging(croissant, 3) && !croissant.moved && !croissant.attacked,
            "held shield blocks one splash without spending an action");
        Damage(croissant, 20);
        Check(croissant.health == startingHp - 20 && Charging(croissant, 3) && Charging(thirdTurn, 1),
            "same-turn second hit damages Croissant and each shield has its own timer");
        NextRound();
        Check(Charging(croissant, 2), "shield has two turns left after one owner turn");
        bytes = SerializationHelpers.ToByteArray(state, state.Version);
        Check(SerializationHelpers.FromByteArray<GameState>(bytes, out var recharging) &&
              Charging(recharging.Map.GetTile(croissant.coordinates).unit, 2), "shield recharge survives save and load");
        NextRound();
        int beforeCooldownHit = croissant.health;
        Damage(croissant, 20);
        Check(Charging(croissant, 1) && croissant.health == beforeCooldownHit - 20,
            "hits during shield cooldown do not restart it");
        NextRound();
        int rechargedHp = croissant.health;
        Damage(croissant, 40);
        Check(croissant.health == rechargedHp && Charging(croissant, 3),
            "shield recharges exactly three owner turns after activation");
        var ordinary = Spawn("defender", 4, 4);
        Damage(ordinary, 20);
        Check(ordinary.health == 130, "stock defenders have no shield");

        foreach (var t in map.Tiles) t.SetUnit(null);
        croissant = Spawn("plcroissant", 3, 3);
        croissant.health = 10;
        var brute = Spawn("giant", 4, 3, enemy);
        state.CurrentPlayerIndex = enemy.Id;
        var posBefore = brute.coordinates;
        var lethal = new AttackCommand(enemy.Id, brute, croissant.coordinates);
        var preview = BattleHelpers.GetBattleResults(state, brute, croissant, true, false);
        Check(lethal.IsValid(state, out _) && !preview.shouldMoveToDefeatedEnemyTile && !Charging(croissant, 3),
            "lethal preview prevents advance without spending the shield");
        lethal.Execute(state);
        Resolve();
        Check(croissant.health == 10 && map.GetTile(croissant.coordinates).unit?.id == croissant.id &&
              brute.coordinates == posBefore && Charging(croissant, 3),
            "shield prevents lethal damage and attacker occupation");

        foreach (var t in map.Tiles) t.SetUnit(null);
        state.CurrentPlayerIndex = player.Id;
        croissant = Spawn("plcroissant", 3, 3);
        var swordsman = Spawn("swordsman", 4, 3, enemy);
        var clash = new AttackCommand(player.Id, croissant, swordsman.coordinates);
        Check(clash.IsValid(state, out _) && BattleHelpers.GetBattleResults(state, croissant, swordsman, true, false)
              .retaliationDamage > 0, "Croissant can attack a retaliating enemy");
        clash.Execute(state);
        Resolve();
        Check(croissant.health == 150 && Charging(croissant, 3) && swordsman.health < 150,
            "shield blocks retaliation while Croissant's attack still lands");

        foreach (var t in map.Tiles) t.SetUnit(null);
        croissant = Spawn("plcroissant", 3, 3);
        raider = Spawn("warrior", 4, 3, enemy);
        var frost = new FreezeUnitAction(enemy.Id, raider.coordinates, croissant.coordinates, 30);
        frost.Execute(state);
        frost.CommitSubActionsToStack(state.ActionStack);
        Resolve();
        Check(croissant.HasEffect(UnitEffect.Frozen) && croissant.health == 150 && Charging(croissant, 3),
            "shield blocks freeze damage and leaves the status intact");
        var aboard = Spawn("plcroissant", 3, 4);
        dock = map.GetTile(aboard.coordinates);
        dock.terrain = TerrainData.Type.Water;
        new EmbarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        Damage(dock.unit, 50);
        Check(dock.unit.health == 150 && Charging(dock.unit, 3), "shield protects Croissant aboard a raft");
        NextRound();
        dock.terrain = TerrainData.Type.Field;
        new DisembarkAction(player.Id, dock.coordinates).Execute(state);
        Resolve();
        Damage(dock.unit, 20);
        Check(dock.unit.health == 130 && Charging(dock.unit, 2), "landing does not reset shield recharge");

        foreach (var t in map.Tiles) t.SetUnit(null);
        croissant = Spawn("plcroissant", 3, 3);
        sora = Spawn("plsora", 3, 4);
        bison = Spawn("plbison", 4, 3);
        Cast(bison);
        shooter = Spawn("plexusiai", 1, 3, enemy);
        shooter.AddEffect((UnitEffect)207);
        shooter.AddEffect(UnitEffect.DoubleReady);
        state.CurrentPlayerIndex = enemy.Id;
        var salvo = new AttackCommand(enemy.Id, shooter, croissant.coordinates);
        Check(salvo.IsValid(state, out _) && Inspired(croissant) && croissant.GetDefence(state) == 350,
            "Croissant can have Inspire, Guard and Magnetic Shield together");
        salvo.Execute(state);
        damages = state.ActionStack.ToArray().Select(a => a.TryCast<AttackAction>())
            .Where(a => a != null && a.Target == croissant.coordinates).Reverse().Select(a => a!.Damage).ToArray();
        Check(damages.Length == 2 && damages.All(d => d > 0) && !Charging(croissant, 3),
            "queuing a double shot does not consume Magnetic Shield");
        Resolve();
        Check(croissant.health == 170 - damages[1] && Charging(croissant, 3) &&
              Inspired(croissant) && croissant.GetDefence(state) == 300,
            "first shot spends Shield and Guard, second deals damage, Inspire remains");

        // Sail the same route with an Imperius giant and with Emperor.
        // The movement splash must resolve before the optional follow-up attack.
        int stockStomp = 0;
        foreach (bool emperor in new[] { false, true })
        {
            var captain = emperor ? player : enemy;
            var shoreOwner = emperor ? enemy : player;
            state.CurrentPlayerIndex = captain.Id;
            foreach (var tile in map.Tiles)
            {
                tile.SetUnit(null);
                tile.terrain = tile.coordinates.X <= 2 && tile.coordinates.Y >= 2
                    ? TerrainData.Type.Water : TerrainData.Type.Field;
                tile.SetExplored(captain.Id, true);
            }
            var passenger = Spawn(emperor ? "plemperor" : "giant", 1, 3, captain);
            var bay = map.GetTile(passenger.coordinates);
            var board = new EmbarkAction(captain.Id, bay.coordinates);
            board.Execute(state);
            board.CommitSubActionsToStack(state.ActionStack);
            Resolve();
            var ship = bay.unit;
            Check(ship.type == UnitData.Type.Juggernaut && ship.HasAbility(UnitAbility.Type.Stomp) &&
                  ship.HasAbility(UnitAbility.Type.Dash) == emperor && !ship.CanAttack(),
                $"Juggernaut boards exhausted with Stomp, Dash={emperor}");
            ship.moved = ship.attacked = false;
            var near = Spawn("giant", 3, 3, shoreOwner);
            var beside = Spawn("giant", 3, 4, shoreOwner);
            var distantTarget = Spawn("giant", 4, 3, shoreOwner);
            var sail = new MoveCommand(captain.Id, ship, new WorldCoordinates(2, 3));
            Check(sail.IsValid(state, out _), "Juggernaut can sail");
            sail.Execute(state);
            Resolve();
            int stomp = 400 - near.health;
            Check(stomp > 0 && beside.health == near.health && distantTarget.health == 400,
                "Juggernaut splashes both adjacent targets on movement");
            var strikeAfterMove = new AttackCommand(captain.Id, ship, near.coordinates);
            if (!emperor)
            {
                stockStomp = stomp;
                Check(!ship.CanAttack() && !strikeAfterMove.IsValid(state, out _),
                    "stock Juggernaut has no attack after moving");
                continue;
            }
            Check(stomp == stockStomp && ship.moved && !ship.CanMove() && ship.CanAttack() &&
                  ship.GetAttackOptions(state, ship.GetRange(state), false).Contains(near.coordinates) &&
                  strikeAfterMove.IsValid(state, out _), "Emperor retains full Stomp and can attack after sailing");
            var sailingSave = SerializationHelpers.ToByteArray(state, state.Version);
            Check(SerializationHelpers.FromByteArray<GameState>(sailingSave, out var sailing) &&
                  sailing.Map.GetTile(ship.coordinates).unit.HasAbility(UnitAbility.Type.Dash) &&
                  strikeAfterMove.IsValid(sailing, out _), "Emperor's naval Dash survives a save after moving");
            strikeAfterMove.Execute(state);
            Resolve();
            Check(near.health < beside.health && !ship.CanAttack() &&
                  !new AttackCommand(captain.Id, ship, beside.coordinates).IsValid(state, out _),
                "Emperor gets exactly one follow-up attack");
            NextRound();
            var beach = map.GetTile(new WorldCoordinates(3, 2));
            var land = new MoveCommand(captain.Id, ship, beach.coordinates);
            Check(land.IsValid(state, out _), "Emperor can land");
            land.Execute(state);
            Resolve();
            Check(beach.unit?.type == passenger.type && !beach.unit.HasAbility(UnitAbility.Type.Dash) &&
                  !beach.unit.CanAttack() && !gld.GetUnitData(UnitData.Type.Juggernaut).HasAbility(UnitAbility.Type.Dash),
                "Emperor loses Dash on landing and the shared hull remains unchanged");
        }
    }
}
