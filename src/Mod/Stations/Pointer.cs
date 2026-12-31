using UnityEngine;
using UnityEngine.UI;

namespace CrewStations
{
    /// <summary>
    /// Lends the mouse to the cockpit, from one press of a key to the next. The game reads the mouse through Rewired, so while
    /// it's on loan that one device is switched off there: moving it doesn't turn the head, and a click can't fire or select
    /// anything. Buttons of the game's own screens are covered as well. Everything else, stick, keyboard and all, goes on, and
    /// so does the trigger. The game holds fire for as long as there's a mouse cursor, so that one stays out of sight, and an
    /// arrow of this plugin's own is where it would be.
    /// </summary>
    internal static class Pointer
    {
        /// <summary>A flag of our own. The game's go up to 256, and the crew system has 0x4000.</summary>
        private const CursorFlags Ours = (CursorFlags)0x2000;

        private const string Me = "pointer";
        private static GameObject? _shield;
        private static RawImage? _arrow;

        public static bool On { get; private set; }

        /// <summary>A menu, the chat, the map or another plugin has the cursor.</summary>
        public static bool OthersWantCursor => (CursorManager.GetFlags() & ~Ours) != CursorFlags.None;

        public static void Take()
        {
            // A button that is down belongs to the game until it's let go.
            if (On || Pressed)
                return;
            On = true;
            CursorManager.SetFlag(Ours, true);
            CrewCore.MouseLoan.Take(Me);
            if (_shield == null)
                _shield = Shield();
            _shield.SetActive(true);
            Follow();
        }

        /// <summary>The arrow goes at once. The game has the mouse back when no button is down any more.</summary>
        public static void GiveBack()
        {
            if (!On)
                return;
            On = false;
            CursorManager.SetFlag(Ours, false);
            // Whoever else has asked for the cursor gets to see it. The game doesn't know that it was hidden here.
            if (OthersWantCursor)
                Cursor.visible = true;
            if (_arrow != null)
                _arrow.enabled = false;
        }

        /// <summary>Every frame, on its own, so the mouse always comes back.</summary>
        public static void Tick()
        {
            if (On)
                Follow();
            else if ((CrewCore.MouseLoan.Has(Me) || (_shield != null && _shield.activeSelf)) && !Pressed)
                Return();
        }

        public static void Force()
        {
            GiveBack();
            Return();
        }

        private static bool Pressed
        {
            get
            {
                for (int button = 0; button < 3; button++)
                    if (Input.GetMouseButton(button) || Input.GetMouseButtonUp(button))
                        return true;
                return false;
            }
        }

        private static void Return()
        {
            CrewCore.MouseLoan.Give(Me);
            if (_shield != null)
                _shield.SetActive(false);
        }

        /// <summary>The arrow is where the mouse is. The game shows its cursor again whenever anything changes about it, so that's looked after here as well.</summary>
        private static void Follow()
        {
            bool others = OthersWantCursor;
            if (Cursor.visible != others)
                Cursor.visible = others;
            if (_arrow == null)
                return;
            // While the mouse turns the head it points at nothing.
            _arrow.enabled = !others && !Glance.Turning;
            float high = Mathf.Max(24f, Screen.height / 40f);
            _arrow.rectTransform.sizeDelta = new Vector2(high * Arrow.Width / Arrow.Height, high);
            _arrow.rectTransform.anchoredPosition = Input.mousePosition;
        }

        /// <summary>Clear glass in front of the game's buttons, which would otherwise get the click too, and the arrow on it.</summary>
        private static GameObject Shield()
        {
            var shield = new GameObject("CrewStations click shield");
            Object.DontDestroyOnLoad(shield);
            Canvas canvas = shield.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            shield.AddComponent<GraphicRaycaster>();
            var sheet = new GameObject("sheet");
            sheet.transform.SetParent(shield.transform, false);
            Image image = sheet.AddComponent<Image>();
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = false;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            var shape = new Texture2D(Arrow.Width, Arrow.Height, TextureFormat.RGBA32, false) { name = "CrewStations arrow", wrapMode = TextureWrapMode.Clamp };
            shape.LoadRawTextureData(Arrow.Draw());
            shape.Apply(false, true);
            Object.DontDestroyOnLoad(shape);
            var arrow = new GameObject("arrow");
            arrow.transform.SetParent(shield.transform, false);
            _arrow = arrow.AddComponent<RawImage>();
            _arrow.texture = shape;
            _arrow.raycastTarget = false;
            _arrow.rectTransform.anchorMin = _arrow.rectTransform.anchorMax = Vector2.zero;
            _arrow.rectTransform.pivot = new Vector2(0f, 1f);
            return shield;
        }
    }
}
