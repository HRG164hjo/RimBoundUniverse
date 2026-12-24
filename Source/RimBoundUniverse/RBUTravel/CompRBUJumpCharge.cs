using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Per-engine presentation for an RBU interstellar charge. The authoritative
    /// state lives in WorldComponent_RBUJumpChargeState; this comp only keeps
    /// the engines locked and draws the charge disc.
    ///
    /// v7.15: the disc (RBUChargeVisual, plan A) is what tells "charging" apart
    /// from "cooling down" - amber, clockwise, filling with progress, versus
    /// the untouched grey vanilla cooldown texture when nothing is charging.
    /// Motes are not saved, so both are recreated on load by CompTick.
    /// </summary>
    public sealed class CompProperties_RBUJumpCharge : CompProperties
    {
        public CompProperties_RBUJumpCharge()
        {
            compClass = typeof(CompRBUJumpCharge);
        }
    }

    public sealed class CompRBUJumpCharge : ThingComp
    {
        private Mote pulse;

        public override void CompTick()
        {
            base.CompTick();
            WorldComponent_RBUJumpChargeState state = WorldComponent_RBUJumpChargeState.Instance;
            if (state == null || !state.IsCharging || !parent.Spawned)
            {
                ClearPulse();
                return;
            }

            Building_GravEngine engine = parent as Building_GravEngine;
            if (engine == null) return;

            // v7.24: once an external system (VGE cooldown tool, Debug reset,
            // another patch) has released the charge, never write the lock
            // again. Re-arming it here is what made the engine snap straight
            // back into cooldown right after finishing.
            if (state.ChargeLockReleased)
            {
                if (engine.cooldownCompleteTick > 0) engine.cooldownCompleteTick = -1;
                ClearPulse();
                return;
            }

            // The engine is parked on a cooldown-like lock so nothing can launch
            // mid-charge. That is gameplay state, not presentation: the ring is
            // drawn separately and looks nothing like a cooldown.
            int until = state.ChargeEndTick;
            if (engine.cooldownCompleteTick != until) engine.cooldownCompleteTick = until;

            if (pulse != null && !pulse.Destroyed) return;
            if (GenTicks.TicksGame % 250 != 0) return;

            float scale = Mathf.Max(parent.def.Size.x, parent.def.Size.z);
            int remaining = Mathf.Max(1, until - GenTicks.TicksGame);
            pulse = MoteMaker.MakeAttachedOverlay(parent, ThingDefOf.Mote_PsyfocusPulse,
                Vector3.zero, scale, remaining) as Mote;
        }

        private void ClearPulse()
        {
            if (pulse != null && !pulse.Destroyed) pulse.Destroy();
            pulse = null;
        }

        // v7.22: the charge disc is NO LONGER drawn from this comp.
        // Building_GravEngine.DrawAt emits its own orb quad and a component draw
        // pass is not a reliable rendering hook, so the disc is drawn once per
        // frame by MapComponent_RBULandingCurtain -> RBUChargeVisual.DrawAll.
    }
}
