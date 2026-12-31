using System.Collections.Generic;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// Who has the countermeasures, beside them on the HUD of everyone aboard. The pilot reads it as soon as somebody else has
    /// them. It's the game's own lettering, copied once, and it goes wherever the game's box goes.
    /// </summary>
    internal static class HolderLine
    {
        private static TextMeshProUGUI? _line;
        private static string _says = "";
        private static float _next;

        /// <summary>Every frame, and looked at four times a second.</summary>
        public static void Tick()
        {
            float now = Time.unscaledTime;
            if (now < _next)
                return;
            _next = now + 0.25f;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            TextMeshProUGUI? name = hud == null ? null : Screens.CountermeasureName(hud);
            string says = name == null ? "" : Now(hud!);
            if (says != _says)
            {
                _says = says;
                if (says.Length > 0)
                    Plugin.Log.LogInfo($"Countermeasures on this HUD: {says}.");
            }
            if (says.Length == 0)
            {
                Remove();
                return;
            }
            if (_line == null)
                _line = Beside(name!);
            _line.color = name!.color;
            if (_line.text != says)
                _line.text = says;
        }

        /// <summary>What it says for the aircraft that this HUD belongs to.</summary>
        private static string Now(CombatHUD hud)
        {
            object? crew = CrewMod.Crew;
            if (crew == null || hud.aircraft == null || !GameManager.GetLocalPlayer(out Player me) || me == null)
                return "";
            List<uint> members = CrewMod.Members(crew);
            bool flies = GameManager.GetLocalAircraft(out Aircraft own) && own == hud.aircraft;
            if (members.Count == 0 || (!flies && CrewMod.Boarded != hud.aircraft))
                return "";
            uint holder = members.Find(member => CrewMod.Counters(crew, member));
            return HudRules.Holder(holder == 0 ? "" : CrewMod.Seat(crew, hud.aircraft, holder), holder == me.NetId || (holder == 0 && flies), flies, !CrewMod.PlayerIsPilot(crew));
        }

        /// <summary>To the left of the game's box, in line with the name in it.</summary>
        private static TextMeshProUGUI Beside(TextMeshProUGUI name)
        {
            TextMeshProUGUI line = Object.Instantiate(name, name.transform.parent, false);
            line.name = "CrewStations countermeasure holder";
            line.raycastTarget = false;
            line.alignment = TextAlignmentOptions.MidlineRight;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            line.overflowMode = TextOverflowModes.Overflow;
            RectTransform place = line.rectTransform, its = name.rectTransform;
            place.anchorMin = new Vector2(0f, its.anchorMin.y);
            place.anchorMax = new Vector2(0f, its.anchorMax.y);
            place.pivot = new Vector2(1f, 0.5f);
            place.anchoredPosition = new Vector2(-10f, its.anchoredPosition.y);
            return line;
        }

        public static void Remove()
        {
            if (_line != null)
                Object.Destroy(_line.gameObject);
            _line = null;
        }
    }
}
