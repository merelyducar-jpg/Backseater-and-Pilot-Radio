using System;
using System.Collections.Generic;
using System.Reflection;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// The HUD's flying figures, such as speed and height, hang right before the panel in the back seat, which has all of them
    /// itself. While a crew member sits at it and doesn't fly, they aren't drawn. They go on working, so every sound and spoken
    /// warning of theirs comes as always, and the words they warn with are still drawn. It's undone as soon as the player leaves
    /// the seat, flies or loses the panel's power. The specialist in the back has no window ahead and never flies, so there nothing of
    /// the pilot's HUD is drawn: no figures, no compass, no ladder. What's left are the marks of targets, the panel with the weapon and
    /// the countermeasures, and the small map. Whatever this crew member has themselves stays as well: the aiming mark of the weapon
    /// they've picked, and what the HUD says about it or about the countermeasures.
    /// </summary>
    internal static class HudFigures
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly HashSet<Type> Flying = new HashSet<Type>
        {
            typeof(PhysicalSpeedGauge), typeof(PhysicalAltitudeGauge), typeof(PhysicalClimbrateGauge), typeof(PhysicalMachIndicator), typeof(PhysicalAoADisplay), typeof(PhysicalAoAIndexer),
            typeof(PhysicalGIndicator), typeof(PhysicalFuelGauge), typeof(PhysicalThrottleGauge), typeof(PhysicalRPMGauge), typeof(PhysicalBearing),
        };

        /// <summary>What they warn with stays. By name, because there's no way to ask for them.</summary>
        private static readonly FieldInfo?[] Warnings =
        {
            typeof(PhysicalSpeedGauge).GetField("overspeedDisplay", Private), typeof(PhysicalAoADisplay).GetField("stallText", Private), typeof(PhysicalRPMGauge).GetField("rpmAlert", Private),
            typeof(PhysicalRPMGauge).GetField("vrsAlert", Private), typeof(PhysicalRPMGauge).GetField("rpmWarningText", Private), typeof(PhysicalRPMGauge).GetField("vrsWarningText", Private),
        };

        /// <summary>The rest of what belongs to flying, by name as well: on the HUD, and on the helmet when one looks to the side.</summary>
        private static readonly FieldInfo?[] Ladder = Array.ConvertAll(new[] { "compassTapeRenderer", "compassIndexRenderer", "pitchLadderRenderer", "waterlineRenderer", "flightPathRenderer", "virtualJoystickPos", "virtualJoystickVector" }, name => typeof(PhysicalHUDCenter).GetField(name, Private));
        private static readonly FieldInfo?[] Helmet = Array.ConvertAll(new[] { "topPanelBearing", "bearingReadout", "attitudeHorizon", "attitudeVector", "attitudeDisc" }, name => typeof(PhysicalHMDCenter).GetField(name, Private));

        /// <summary>The aiming mark of whatever weapon is picked.</summary>
        private static readonly FieldInfo?[] Aim = { typeof(PhysicalHUDCenter).GetField("reticleMountPoint", Private) };

        private static readonly List<Renderer> _hidden = new List<Renderer>();
        private static float _next;
        private static bool _all, _armed, _counters;

        public static void Tick()
        {
            PhysicalHUDAppManager figures = SceneSingleton<PhysicalHUDAppManager>.i;
            bool all = Specialist.NoWindow;
            if (!(all || Station.HasFigures) || !Settings.HideFigures || figures == null || figures.Apps == null)
            {
                Restore();
                return;
            }
            bool armed = CrewMod.Armed, counters = CrewMod.HasCounters;
            if (all != _all || (all && (armed != _armed || counters != _counters)))
                Restore();
            (_all, _armed, _counters) = (all, armed, counters);
            // Some of them come a moment later, and lettering can get more parts.
            float now = Time.unscaledTime;
            if (_hidden.Count > 0 && now < _next)
                return;
            _next = now + 0.5f;
            bool first = _hidden.Count == 0;
            foreach (PhysicalHUDApp figure in figures.Apps)
                if (figure != null && (all ? !Own(figure) : Flying.Contains(figure.GetType())))
                    foreach (Renderer part in figure.GetComponentsInChildren<Renderer>(true))
                        if (all || !Warns(figure, part.transform))
                            Hide(part);
            PhysicalHUDRoot root = SceneSingleton<PhysicalHUDRoot>.i;
            PhysicalHUDCenter? ahead = root == null ? null : root.HUDCenterController;
            if (all && root != null)
            {
                Hide(ahead, Ladder);
                if (!armed)
                    Hide(ahead, Aim);
                Hide(root.HMDCenterController, Helmet);
            }
            else if (ahead != null)
                foreach (Renderer? part in new Renderer?[] { ahead.CompassTapeRenderer, ahead.CompassInRenderer })
                    if (part != null)
                        Hide(part);
            if (first && _hidden.Count > 0)
                Plugin.Log.LogInfo(all ? $"The pilot's HUD isn't drawn in the specialist's seat: {_hidden.Count} parts." : $"The HUD's flying figures aren't drawn while this seat has its panel: {_hidden.Count} parts. Its warnings are.");
        }

        public static void Restore()
        {
            if (_hidden.Count == 0)
                return;
            foreach (Renderer part in _hidden)
                if (part != null)
                    part.forceRenderingOff = false;
            _hidden.Clear();
            Plugin.Log.LogInfo("The HUD's flying figures are back.");
        }

        /// <summary>It's about something that this crew member has.</summary>
        private static bool Own(PhysicalHUDApp figure) =>
            (_counters && figure is PhysicalCounterMeasureIndicator) || (_armed && (figure is PhysicalWeaponIndicator || figure is PhysicalTurretAutoIndicator));

        private static bool Warns(PhysicalHUDApp figure, Transform part)
        {
            foreach (FieldInfo? field in Warnings)
                if (field != null && field.DeclaringType == figure.GetType() && field.GetValue(figure) is Component words && words != null && part.IsChildOf(words.transform))
                    return true;
            return false;
        }

        private static void Hide(Component? of, FieldInfo?[] parts)
        {
            if (of == null)
                return;
            foreach (FieldInfo? field in parts)
                if (field?.GetValue(of) is Component part && part != null)
                    foreach (Renderer one in part.GetComponentsInChildren<Renderer>(true))
                        Hide(one);
        }

        /// <summary>Unity's own switch for this, next to the one that the game uses. Whatever is off already isn't ours.</summary>
        private static void Hide(Renderer part)
        {
            if (part.forceRenderingOff)
                return;
            part.forceRenderingOff = true;
            _hidden.Add(part);
        }
    }
}
