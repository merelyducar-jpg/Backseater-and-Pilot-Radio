using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CrewStations
{
    /// <summary>
    /// The game's cockpit screens. Some of their fields are private and have no way to ask for them, so they are read by
    /// name. They're looked up once at the start, and only two are ever written to: in <see cref="SetTargets"/>. One screen is
    /// turned to another of its pages: in <see cref="Turn"/>.
    /// </summary>
    internal static class Screens
    {
        private const string TargetPage = "target picture";
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        private static FieldInfo _scope = null!, _front = null!, _camera = null!, _renderer = null!, _tactical = null!, _targetPage = null!, _landingPage = null!, _clock = null!, _hidesClock = null!, _lettering = null!, _targetText = null!, _landingText = null!, _targets = null!, _overlay = null!, _overlayTargets = null!;

        /// <summary>Only for a line on the HUD. Without it there's no line, and everything else goes on.</summary>
        private static readonly FieldInfo? _countermeasures = typeof(CombatHUD).GetField("countermeasureName", Private);

        /// <summary>The name of the countermeasures on the HUD, or null when that isn't there.</summary>
        public static TextMeshProUGUI? CountermeasureName(CombatHUD hud) => _countermeasures?.GetValue(hud) is TextMeshProUGUI name && name != null ? name : null;

        /// <returns>What's missing, or null when everything is there.</returns>
        public static string? Find()
        {
            string? missing = null;
            FieldInfo Field(Type type, string name)
            {
                FieldInfo? field = type.GetField(name, Private);
                if (field == null)
                    missing ??= type.Name + "." + name;
                return field!;
            }
            _front = Field(typeof(Cockpit), "tacScreenRender");
            _tactical = Field(typeof(Cockpit), "tacScreen");
            _targetPage = Field(typeof(TacScreen), "targetCamDisplay");
            _landingPage = Field(typeof(TacScreen), "landingCamDisplay");
            _clock = Field(typeof(TacScreen), "timeObject");
            _hidesClock = Field(typeof(TacScreen), "targetCamHidesTime");
            _scope = Field(typeof(TacScreen), "renderTexture");
            _camera = Field(typeof(TargetCam), "cam");
            _lettering = Field(typeof(TargetCam), "UICam");
            _targetText = Field(typeof(TargetCam), "canvasObjectTarget");
            _landingText = Field(typeof(TargetCam), "canvasObjectLanding");
            _targets = Field(typeof(TargetCam), "targetList");
            _overlay = Field(typeof(TargetCam), "targetScreenUI");
            _overlayTargets = Field(typeof(TargetScreenUI), "targetList");
            _renderer = Field(typeof(UniversalAdditionalCameraData), "m_RendererIndex");
            return missing;
        }

        /// <summary>
        /// What the cockpit's screens are drawn on: one object for all of them. The game names it in most aircraft. In the Medusa it
        /// names the whole cockpit there, whose finish is the picture sheet of all its parts, and in the Chicane nothing. Those two have a screen
        /// object all the same, which is looked up by its name.
        /// </summary>
        public static Renderer? FrontOf(Aircraft aircraft)
        {
            Renderer? named = CockpitOf(aircraft) is Cockpit cockpit ? _front.GetValue(cockpit) as Renderer : null;
            if (named != null && Front.IsScreen(named.name))
                return named;
            foreach (string name in Front.Names)
                if (Specialist.Named(aircraft, name) is Renderer screen)
                    return screen;
            return null;
        }

        /// <summary>By way of the cockpit's own part: on the PC that flies the aircraft, its parts aren't under it.</summary>
        private static Cockpit? CockpitOf(Aircraft aircraft)
        {
            Cockpit? found = aircraft.cockpit == null ? null : aircraft.cockpit.GetComponentInChildren<Cockpit>(true);
            return found == null ? null : found;
        }

        public static Camera? TargetCamera(Aircraft aircraft) => aircraft.targetCam == null ? null : _camera.GetValue(aircraft.targetCam) as Camera;

        /// <summary>
        /// For the solo test, where the crew system has no picture to hand out: the pilot's own target picture, the same one as
        /// on the left screen, and the lettering to go over it. False while no target is on that camera.
        /// </summary>
        public static bool TargetPicture(Aircraft aircraft, out Texture picture, out Texture? symbols)
        {
            Camera? camera = TargetCamera(aircraft), lettering = aircraft.targetCam == null ? null : _lettering.GetValue(aircraft.targetCam) as Camera;
            Texture? seen = camera == null ? null : camera.targetTexture, words = lettering == null ? null : lettering.targetTexture;
            picture = (seen != null ? seen : words)!;
            symbols = words != null && words != picture ? words : null;
            return picture != null && (On(_targetText, aircraft.targetCam) || PageOf(aircraft) == TargetPage);
        }

        /// <summary>For the log, when that picture doesn't come: everything it's decided by.</summary>
        public static string TargetCameraNow(Aircraft aircraft)
        {
            Camera? camera = TargetCamera(aircraft);
            return $"left screen shows the {PageOf(aircraft)}, target camera {(camera == null ? "missing" : camera.enabled ? "on" : "off")}, its lettering {(On(_targetText, aircraft.targetCam) ? "on" : "off")}, picture {(camera == null || camera.targetTexture == null ? "none" : camera.targetTexture.name)}";
        }

        /// <summary>The aircraft's target camera, once the game has set it up on this PC.</summary>
        public static TargetCam? StartedCamera(Aircraft aircraft) => TargetCamera(aircraft) == null ? null : aircraft.targetCam;

        /// <summary>What a target camera has on now, told the way the crew system tells it.</summary>
        public static Showing Shows(TargetCam of) =>
            !(_camera.GetValue(of) is Camera camera) || camera == null || !camera.enabled ? Showing.Nothing
            : On(_targetText, of) ? Showing.Targets : On(_landingText, of) ? Showing.Landing : Showing.Nothing;

        /// <summary>The list of targets that camera looks at.</summary>
        public static List<Unit>? TargetsOf(TargetCam of) => _targets.GetValue(of) as List<Unit>;

        /// <summary>
        /// Gives a target camera, and the lettering over its picture, another list to look at. The only place where this plugin
        /// puts something into one of the game's own fields. Both only decide what this PC draws there.
        /// </summary>
        /// <param name="only">Only where this list is now, or null for wherever there is one.</param>
        public static void SetTargets(TargetCam of, List<Unit> targets, List<Unit>? only)
        {
            foreach ((FieldInfo field, UnityEngine.Object? on) in new[] { (_targets, of), (_overlayTargets, _overlay.GetValue(of) as UnityEngine.Object) })
                if (on != null && field.GetValue(on) is List<Unit> has && !ReferenceEquals(has, targets) && (only == null || ReferenceEquals(has, only)))
                    field.SetValue(on, targets);
        }

        private static bool On(FieldInfo field, UnityEngine.Object? of) => of != null && field.GetValue(of) is GameObject shown && shown != null && shown.activeSelf;

        /// <summary>Which of the pipeline's renderers a camera uses, by number.</summary>
        public static int RendererOf(UniversalAdditionalCameraData camera) => (int)_renderer.GetValue(camera);

        /// <summary>For the pilot: looking out of the seat of this aircraft.</summary>
        public static bool InCockpitView(Aircraft aircraft)
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            return view != null && view.followingUnit == aircraft && view.currentState == view.cockpitState;
        }

        /// <summary>
        /// The game's own cockpit screen, as this PC draws it. The cockpit knows the pilot's. For a crew member the crew system
        /// puts one of their own under the cockpit.
        /// </summary>
        private static TacScreen? ScreenOf(Aircraft aircraft)
        {
            if (ReferenceEquals(aircraft, _screenOf) && (_screen != null || Time.unscaledTime < _look))
                return _screen;
            _screenOf = aircraft;
            _look = Time.unscaledTime + 1f;
            Cockpit? cockpit = CockpitOf(aircraft);
            _screen = cockpit == null ? null : _tactical.GetValue(cockpit) as TacScreen;
            if (_screen == null && cockpit != null)
                _screen = cockpit.GetComponentInChildren<TacScreen>(true);
            return _screen = _screen == null ? null : _screen;
        }

        private static Aircraft? _screenOf;
        private static TacScreen? _screen;
        private static float _look;

        /// <summary>The live picture of the cockpit's own screen, or null while there's none.</summary>
        public static Texture? ScopePicture(Aircraft aircraft) => ScreenOf(aircraft) is TacScreen screen && _scope.GetValue(screen) is RenderTexture picture && picture != null ? picture : null;

        /// <summary>Whether the clock was on beside the landing picture, once that has been seen.</summary>
        private static bool? _clockLanding;

        /// <summary>Which of its pages the game's own cockpit screen is on now: the radar's, where there's no picture, or one of the two pictures. Null without a screen.</summary>
        public static Showing? PageNow(Aircraft aircraft) =>
            !(ScreenOf(aircraft) is TacScreen screen) ? (Showing?)null : On(_targetPage, screen) ? Showing.Targets : On(_landingPage, screen) ? Showing.Landing : Showing.Nothing;

        /// <summary>The same for the log.</summary>
        public static string PageOf(Aircraft aircraft) => Name(PageNow(aircraft));

        public static string Name(Showing? page) => page == null ? "none" : page == Showing.Targets ? TargetPage : page == Showing.Landing ? "landing picture" : "map";

        /// <summary>
        /// Turns a crew member's own cockpit screen to one of its pages: the radar's, or a picture that the camera behind it has
        /// on. That camera stays as it is, for their other display. Straight on that one screen and not through the game's event
        /// for it, which is how the crew system does this too.
        /// </summary>
        public static void Turn(Aircraft aircraft, Showing page)
        {
            if (!(PageNow(aircraft) is Showing on) || on == page || !(ScreenOf(aircraft) is TacScreen screen)
                || !(_targetPage.GetValue(screen) is GameObject target) || !(_landingPage.GetValue(screen) is GameObject landing) || target == null || landing == null)
                return;
            // On some screens a picture takes the clock's place.
            if ((bool)_hidesClock.GetValue(screen) && _clock.GetValue(screen) is GameObject clock && clock != null)
            {
                if (on == Showing.Landing)
                    _clockLanding = clock.activeSelf;
                clock.SetActive(page == Showing.Nothing || (page == Showing.Landing && (_clockLanding ?? clock.activeSelf)));
            }
            target.SetActive(page == Showing.Targets);
            landing.SetActive(page == Showing.Landing);
        }
    }
}
