using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CrewStations
{
    /// <summary>What the cockpit really has, once for each aircraft. Written to the log and used for nothing else. No names and no positions in the world.</summary>
    internal static class Inventory
    {
        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColour = Shader.PropertyToID("_EmissionColor");

        public static void Write(Aircraft aircraft, Renderer front)
        {
            Material material = front.sharedMaterial;
            Texture atlas = material.HasProperty(EmissionMap) ? material.GetTexture(EmissionMap) : null!;
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            Camera? target = Screens.TargetCamera(aircraft);
            var lines = new List<string>
            {
                $"aircraft  {aircraft.definition.jsonKey}, {aircraft.definition.unitName}, seats {string.Join(", ", Enumerable.Range(0, aircraft.pilots.Length).Select(seat => $"{seat} {CrewMod.SeatAt(aircraft, seat)}"))}",
                $"screen    {front.name}, layer {front.gameObject.layer}, {front.sharedMaterials.Length} material slot(s), {material.name}, {material.shader.name}, one texture for all glasses: {Of(atlas)}, brightness {(material.HasProperty(EmissionColour) ? material.GetColor(EmissionColour).r : 0f):0.00}",
                $"display   right glass, seat {Shape.Seat}, {(Shape.Right - Shape.Left) * 1000f:0} mm wide, texture {Shape.TextureLeft:0.000} to {Shape.TextureRight:0.000} by {Shape.TextureBottom:0.000} to {Shape.TextureTop:0.000}, the same part as the left glass",
                "view      " + Of(view == null ? null : view.mainCamera),
                "cockpit   " + Of(view == null ? null : view.cockpitCamRender),
                "target    " + Of(target),
                "nose      no picture of the game's own, " + (CrewMod.HasCamera(aircraft) ? "the crew system knows its place" : "and the crew system has no place for it"),
                $"graphics  {SystemInfo.graphicsDeviceType}, {QualitySettings.activeColorSpace}, screen {Screen.width}x{Screen.height}",
            };
            Plugin.Log.LogInfo("Cockpit inventory\n  " + string.Join("\n  ", lines));
        }

        /// <summary>Asked for by the binding sheet: where the crew member really sits once there's power.</summary>
        public static void Seat(Aircraft aircraft, Renderer front)
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (view == null || view.cockpitCamRender == null)
                return;
            Transform eye = view.cockpitCamRender.transform;
            Vector3 at = front.transform.InverseTransformPoint(eye.position), looks = front.transform.InverseTransformDirection(eye.forward);
            Plugin.Log.LogInfo($"Seat with power: ignition {(aircraft.Ignition ? "on" : "off")}, eye at ({at.x:0.000}, {at.y:0.000}, {at.z:0.000}) m from the screen object, looking ({looks.x:0.00}, {looks.y:0.00}, {looks.z:0.00}), field of view {view.cockpitCamRender.fieldOfView:0}.");
        }

        private static string Of(Texture? texture) => texture == null ? "none" : $"{texture.name} {texture.width}x{texture.height} {texture.graphicsFormat}";

        private static string Of(Camera? camera)
        {
            if (camera == null)
                return "none";
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            return $"{camera.name}, {data.renderType}, renderer {Screens.RendererOf(data)}, {(camera.enabled ? "on" : "off")}, sees {camera.nearClipPlane:0.##} to {camera.farClipPlane:0} m, {camera.fieldOfView:0} degrees, layers 0x{camera.cullingMask:X}, "
                   + $"looks {(data.renderPostProcessing ? $"0x{data.volumeLayerMask.value:X}" : "none")}, draws to {(camera.targetTexture == null ? "the screen" : Of(camera.targetTexture))}";
        }
    }

    /// <summary>
    /// For the test where the WSO uses the display while the pilot uses theirs. On the pilot's own PC this writes down
    /// whenever their own page, view, map or targets change, so the log can show that nothing did. It changes nothing.
    /// </summary>
    internal static class PilotWatch
    {
        private static string _last = "";
        private static float _next;

        public static void Tick()
        {
            if (Time.unscaledTime < _next)
                return;
            _next = Time.unscaledTime + 0.25f;
            if (!GameManager.GetLocalAircraft(out Aircraft own) || own == null || own.disabled || own.definition == null || own.definition.jsonKey != Shape.Vehicle || CrewMod.Boarded != null
                || !(CrewMod.Crew is object crew) || CrewMod.Members(crew).Count == 0)
            {
                _last = "";
                return;
            }
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            string targets = hud == null || hud.aircraft != own ? "none" : string.Join(" ", (hud.GetTargetList() ?? new List<Unit>()).Where(unit => unit != null).Select(unit => unit.persistentID.Id));
            string now = $"cockpit screen {Screens.PageOf(own)}, view {CameraStateManager.cameraMode}, big map {(DynamicMap.mapMaximized ? "open" : "closed")}, "
                         + $"map scale {(map == null ? 0f : map.mapScaleCurrent):0.00}, targets [{targets}]";
            if (now == _last)
                return;
            Plugin.Log.LogInfo($"Pilot's own side {(_last.Length == 0 ? "with crew aboard" : "changed")}: {now}.");
            _last = now;
        }
    }
}
