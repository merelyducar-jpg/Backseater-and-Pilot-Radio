using System.Collections.Generic;
using CrewStations;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace CrewCore
{
    /// <summary>
    /// The strip with an invite, at the top of the screen for as long as it's open. The game's own line of text is gone after three
    /// seconds, and somebody who's picking an aircraft in a menu may not see it at all.
    /// </summary>
    internal static class InviteStrip
    {
        /// <summary>How wide it is for the height of the game's window, and how far down.</summary>
        private const float Wide = 0.72f, Down = 0.11f;

        private static GameObject? _canvas;
        private static RawImage? _image;
        private static Texture2D? _texture;
        private static Painter? _painter;
        private static List<Spot> _spots = new List<Spot>();
        private static string _shown = "";
        private static On _pressed;
        private static uint _said;

        public static void Tick()
        {
            Invites.One? invite = BoardWindow.Open || GameplayUI.GameIsPaused ? null : CrewNet.MyInvite;
            if (!(invite is Invites.One one) || !(Game.Find(one.Aircraft) is Aircraft aircraft) || !(aircraft.Player is Player pilot) || pilot == null)
            {
                if (CrewNet.MyInvite == null)
                    _said = 0;
                Hide();
                return;
            }
            string who = Letters.Plain(Game.NameOf(pilot.NetId), "A PILOT", 24).ToUpperInvariant(), type = Letters.Plain(aircraft.definition.unitName, "AIRCRAFT", 30).ToUpperInvariant(), seat = Game.SeatName(aircraft, one.Seat);
            if (_said != one.Aircraft)
            {
                _said = one.Aircraft;
                CrewClient.Say($"{who} invites you aboard. {CrewClient.YesKey}: yes, {CrewClient.NoKey}: no");
            }
            Make();
            float wide = Mathf.Min(Screen.height * Wide, Screen.width * 0.9f), high = wide * InvitePage.Height / InvitePage.Width, top = Screen.height * Down;
            RectTransform place = _image!.rectTransform;
            place.sizeDelta = new Vector2(wide, high);
            place.anchoredPosition = new Vector2(0f, -top);
            float x = (Input.mousePosition.x - (Screen.width - wide) / 2f) / wide * InvitePage.Width, y = (Screen.height - top - Input.mousePosition.y) / high * InvitePage.Height;
            // Without a pointer on the screen there's nothing to click with, only the keys.
            On over = Cursor.visible && !PilotRadio.RadioMenu.Covers(Input.mousePosition) ? BoardPage.Under(_spots, x, y, false).What : On.None;
            if (Input.GetMouseButtonDown(0))
                _pressed = over;
            else if (Input.GetMouseButtonUp(0))
            {
                if (over != On.None && over == _pressed)
                    CrewClient.Answer(one.Aircraft, over == On.Yes);
                _pressed = On.None;
            }
            string now = $"{who}|{type}|{seat}|{over}|{CrewClient.YesKey}|{CrewClient.NoKey}";
            if (now == _shown)
                return;
            _shown = now;
            _spots = new List<Spot>();
            InvitePage.Draw(_painter!, who, $"ABOARD THEIR {type}, AS {seat}", CrewClient.YesKey.ToUpperInvariant(), CrewClient.NoKey.ToUpperInvariant(), over, _spots);
            _texture!.LoadRawTextureData(_painter!.Pixels);
            _texture.Apply(false);
        }

        private static void Hide()
        {
            _pressed = On.None;
            if (_canvas != null && _canvas.activeSelf)
                _canvas.SetActive(false);
        }

        private static void Make()
        {
            if (_canvas != null)
            {
                if (!_canvas.activeSelf)
                    _canvas.SetActive(true);
                return;
            }
            _shown = "";
            _canvas = new GameObject(Mod.Name + " invite");
            Object.DontDestroyOnLoad(_canvas);
            Canvas canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 499;
            var picture = new GameObject("strip");
            picture.transform.SetParent(_canvas.transform, false);
            _texture = new Texture2D(InvitePage.Width, InvitePage.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _image = picture.AddComponent<RawImage>();
            _image.texture = _texture;
            // So a click on it doesn't press what's under it in the game's menu.
            _image.raycastTarget = true;
            RectTransform place = _image.rectTransform;
            place.anchorMin = place.anchorMax = new Vector2(0.5f, 1f);
            place.pivot = new Vector2(0.5f, 1f);
            _canvas.AddComponent<GraphicRaycaster>();
            _painter = new Painter(InvitePage.Width, InvitePage.Height);
        }
    }
}
