using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Authoritative state of the automatic interstellar charge. No colonist,
    /// no job: the player confirms once and the drive charges over in-game days.
    /// World.FillComponents() auto-instantiates every non-abstract WorldComponent
    /// subclass, so no Def is needed for registration.
    ///
    /// Interruption rules: engine count below the interstellar threshold,
    /// loss of power, or map unload. Failure applies a (VGE-reducible) cooldown.
    /// </summary>
    public sealed class WorldComponent_RBUJumpChargeState : WorldComponent
    {
        public static WorldComponent_RBUJumpChargeState Instance;

        public RBUChargeState State = RBUChargeState.Idle;
        public RBUJumpMode Mode = RBUJumpMode.Interstellar;
        public int ChargeTicks;
        public int RequiredTicks;
        public string TargetSystemId;
        public string TargetPlanetId;
        public int SystemX;
        public int SystemY;
        public int PlanetIndex;
        public int MoonIndex = -1;
        /// <summary>v7.4: cached end tick of the charge, so per-engine CompTick
        /// no longer rescans the whole map to read engines[0].</summary>
        public int EndTick;

        /// <summary>

        private bool checkedThisTick;

        public WorldComponent_RBUJumpChargeState(World world) : base(world)
        {
            Instance = this;
        }

        public bool IsCharging { get { return State == RBUChargeState.Charging; } }
        public bool IsReady { get { return State == RBUChargeState.Ready; } }

        /// <summary>v7.14: whole days still to charge, for gizmo tooltips.</summary>
        public int DaysLeft
        {
            get
            {
                int left = Math.Max(0, RequiredTicks - ChargeTicks);
                return left / RBUGravshipJumpRules.TicksPerDay + 1;
            }
        }

        public int ChargeEndTick
        {
            get
            {
                if (EndTick > 0) return EndTick;
                return GenTicks.TicksGame + Math.Max(0, RequiredTicks - ChargeTicks);
            }
        }

        public void Begin(RBUJumpMode mode, string targetSystemId, string targetPlanetId,
            int systemX, int systemY, int planetIndex, int moonIndex)
        {
            Mode = mode;
            TargetSystemId = targetSystemId ?? string.Empty;
            TargetPlanetId = targetPlanetId ?? string.Empty;
            SystemX = systemX;
            SystemY = systemY;
            PlanetIndex = planetIndex;
            MoonIndex = moonIndex;
            ChargeTicks = 0;
            RequiredTicks = RBUGravshipJumpRules.TicksFromDays(RBUGravshipJumpRules.InterstellarChargeDays);
            // v7.24: a new charge starts with the lock under RBU's control again.
            ChargeLockReleased = false;
            State = RBUChargeState.Charging;

            Map map = Find.CurrentMap;
            if (map == null) { Abort(RBUText.T("Charge_NoMap")); return; }
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
            if (engines.Count < RBUGravshipJumpRules.InterstellarMinEngines)
            {
                Abort(RBUText.T("Charge_Require") +
                      RBUGravshipJumpRules.InterstellarMinEngines + RBUText.T("Gizmo_Engines"));
                return;
            }
            // Temporary cooldown: makes every engine show the vanilla/VGE
            // cooldown graphic and blocks any ordinary launch while charging.
            EndTick = GenTicks.TicksGame + RequiredTicks;
            int until = EndTick;
            for (int i = 0; i < engines.Count; i++) engines[i].cooldownCompleteTick = until;
            Messages.Message(RBUText.T("Charge_Charging") +
                             RBUGravshipJumpRules.InterstellarChargeDays + RBUText.T("Charge_Days"),
                             MessageTypeDefOf.NeutralEvent, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref State, "RBU_ChargeState", RBUChargeState.Idle);
            Scribe_Values.Look(ref Mode, "RBU_ChargeMode", RBUJumpMode.Interstellar);
            Scribe_Values.Look(ref ChargeTicks, "RBU_ChargeTicks", 0);
            Scribe_Values.Look(ref RequiredTicks, "RBU_RequiredTicks", 0);
            Scribe_Values.Look(ref TargetSystemId, "RBU_ChargeTargetSystem", string.Empty);
            Scribe_Values.Look(ref TargetPlanetId, "RBU_ChargeTargetPlanet", string.Empty);
            Scribe_Values.Look(ref SystemX, "RBU_ChargeSystemX", 0);
            Scribe_Values.Look(ref SystemY, "RBU_ChargeSystemY", 0);
            Scribe_Values.Look(ref PlanetIndex, "RBU_ChargePlanetIndex", 0);
            Scribe_Values.Look(ref MoonIndex, "RBU_ChargeMoonIndex", -1);
            Scribe_Values.Look(ref EndTick, "RBU_ChargeEndTick", 0);
            // v7.24: without this a reload could re-arm a lock the player had
            // already cleared, putting the engine back on cooldown.
            Scribe_Values.Look(ref ChargeLockReleased, "RBU_ChargeLockReleased", false);
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            Instance = this;
            if (!fromLoad || State != RBUChargeState.Charging) return;

            Map map = Find.CurrentMap;
            List<Building_GravEngine> engines = map == null
                ? new List<Building_GravEngine>() : RBUGravEngineSet.Collect(map);
            if (map == null || engines.Count < RBUGravshipJumpRules.InterstellarMinEngines)
            {
                Abort(RBUText.T("Charge_Unload"));
                return;
            }
            // Restore the temporary cooldown used for the cooldown graphic.
            EndTick = GenTicks.TicksGame + Math.Max(0, RequiredTicks - ChargeTicks);
            int until = EndTick;
            for (int i = 0; i < engines.Count; i++) engines[i].cooldownCompleteTick = until;
        }

        /// <summary>
        /// v7.15/v7.24 - the engine-cooldown fallback.
        ///
        /// The charge is modelled on the engine's own cooldown timer: while
        /// charging, RBU parks every engine on cooldownCompleteTick and mirrors
        /// it every tick. That makes the charge vulnerable to anything else
        /// that owns that timer - VGE (heatsink reduction, remote reset, the
        /// "reset cooldown" tool), a vanilla/Debug reset, or another patch
        /// shortening it. If the timer is cleared or reaches zero, the player
        /// has been told "engine ready" while RBU still reports "charging".
        ///
        /// v7.24 fixes a deadlock this check created: CompRBUJumpCharge rewrites
        /// the lock on every tick it runs, so an external clear was immediately
        /// undone and the charge never completed - the reported "engine finishes
        /// cooling, then instantly goes back on cooldown". The rule is now:
        ///
        ///   * an external release must be CONSUMED (the lock is left at -1),
        ///     never re-armed, and the charge finishes at once;
        ///   * otherwise the charge finishes on its own duration, which is
        ///     tracked independently of the engine timer.
        /// </summary>
        private bool TryCompleteFromEngineCooldown(List<Building_GravEngine> engines)
        {
            if (engines == null || engines.Count == 0) return false;
            int now = GenTicks.TicksGame;

            int released = -1;
            for (int i = 0; i < engines.Count; i++)
            {
                if (engines[i] == null) continue;
                if (engines[i].cooldownCompleteTick <= now)
                {
                    released = i;
                    break;
                }
            }
            if (released < 0) return false;

            // v7.24: consume the signal. Release every engine and remember that
            // CompRBUJumpCharge must stop re-arming the lock, otherwise the next
            // tick writes the charge end back and the engine looks re-cooled.
            ChargeLockReleased = true;
            EndTick = 0;
            for (int i = 0; i < engines.Count; i++)
                if (engines[i] != null) engines[i].cooldownCompleteTick = -1;

            RBULog.Message("[RBU] Engine cooldown cleared externally while charging (progress " +
                           ChargeTicks + "/" + RequiredTicks + "); completing the charge early.");
            Complete();
            return true;
        }

        /// <summary>
        /// v7.24: set when an external system released the charge lock. While it
        /// is set, CompRBUJumpCharge must not write cooldownCompleteTick again -
        /// doing so resurrected the cooldown the player had just cleared.
        /// </summary>
        public bool ChargeLockReleased;

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            checkedThisTick = false;
            if (State != RBUChargeState.Charging) return;

            if (ChargeTicks < RequiredTicks) ChargeTicks++;

            if (GenTicks.TicksGame % 250 == 0 && !checkedThisTick)
            {
                checkedThisTick = true;
                Map map = Find.CurrentMap;
                if (map == null)
                {
                    Abort(RBUText.T("Charge_Unload"));
                    return;
                }
                List<Building_GravEngine> engines = RBUGravEngineSet.Collect(map);
                if (engines.Count < RBUGravshipJumpRules.InterstellarMinEngines)
                {
                    Abort(RBUText.T("Charge_AbortFew") +
                          RBUGravshipJumpRules.InterstellarMinEngines + RBUText.T("Charge_Few"));
                    return;
                }
                for (int i = 0; i < engines.Count; i++)
                {
                    CompPowerTrader power = engines[i].TryGetComp<CompPowerTrader>();
                    if (power != null && !power.PowerOn)
                    {
                        Abort(RBUText.T("Charge_AbortPower"));
                        return;
                    }
                }
                // v7.15: the engine-cooldown fallback. Runs every 250 ticks,
                // before the natural completion test, so an external system
                // clearing the engine lock always ends in "ready", never in a
                // "still charging" UI over ready engines.
                if (TryCompleteFromEngineCooldown(engines)) return;            }

            if (ChargeTicks >= RequiredTicks) Complete();
        }

        private void Complete()
        {
            State = RBUChargeState.Ready;
            EndTick = 0;
            Map map = Find.CurrentMap;
            if (map != null) RBUGravEngineSet.ClearCooldown(RBUGravEngineSet.Collect(map));
            Messages.Message(RBUText.T("Charge_Ready"),
                             MessageTypeDefOf.PositiveEvent, true);
        }

        public void Abort(string reason)
        {
            if (State != RBUChargeState.Charging) return;
            State = RBUChargeState.Cooldown;
            ChargeTicks = 0;
            EndTick = 0;
            Map map = Find.CurrentMap;
            if (map != null)
            {
                RBUGravEngineSet.SetBaseCooldown(RBUGravEngineSet.Collect(map),
                    RBUGravshipJumpRules.ChargeFailureCooldownDays);
            }
            Messages.Message(RBUText.T("Charge_Failed") + reason + RBUText.T("Charge_Recover") +
                             RBUGravshipJumpRules.ChargeFailureCooldownDays + RBUText.T("Charge_Recover2"),
                             MessageTypeDefOf.NegativeEvent, true);
            RBULog.Warning("[RBU] " + reason);
        }

        public void Consume()
        {
            State = RBUChargeState.Spent;
            ChargeTicks = 0;
            RequiredTicks = 0;
            EndTick = 0;
        }

        /// <summary>Ritual interruption should not waste days of charging.</summary>
        public void RestoreReadyIfInterrupted()
        {
            if (State == RBUChargeState.Spent || State == RBUChargeState.Idle) return;
            if (State == RBUChargeState.Ready) return;
            State = RBUChargeState.Ready;
            Map map = Find.CurrentMap;
            if (map != null) RBUGravEngineSet.ClearCooldown(RBUGravEngineSet.Collect(map));
        }

        public string StatusLabel()
        {
            switch (State)
            {
                case RBUChargeState.Charging:
                    int left = Math.Max(0, RequiredTicks - ChargeTicks);
                    return RBUText.T("Charge_Status") + (left / RBUGravshipJumpRules.TicksPerDay + 1) + RBUText.T("Charge_Left");
                case RBUChargeState.Ready:
                    return RBUText.T("Charge_ReadyShort");
                case RBUChargeState.Cooldown:
                    return RBUText.T("Charge_Cooling");
                default:
                    return RBUText.T("Charge_Idle");
            }
        }
    }

    public enum RBUChargeState
    {
        Idle,
        Charging,
        Ready,
        Spent,
        Cooldown
    }
}
