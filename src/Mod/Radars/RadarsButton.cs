using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RadarsLayer
{
    /// <summary>
    /// The RDR button beside the full map. It takes over one of the game's own unused side buttons, the ones labelled "-",
    /// so the game shows and hides it with the rest and it lies outside the map, where a press can't select or drag anything.
    /// </summary>
    internal sealed class RadarsButton
    {
        /// <summary>Three letters, like the game's own BDF, MAP and HUD, so it fits at their size.</summary>
        private const string Label = "RDR";
        private const string FrameName = "RadarsLayer.Frame";
        private const string AddedName = "RadarsLayer.Button";

        private static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> LeftButtons =
            AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("leftButtons");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<Button>> RightButtons =
            AccessTools.FieldRefAccess<VirtualMFD, List<Button>>("rightButtons");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> LeftScreens =
            AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("leftScreens");
        private static readonly AccessTools.FieldRef<VirtualMFD, List<MFDScreen>> RightScreens =
            AccessTools.FieldRefAccess<VirtualMFD, List<MFDScreen>>("rightScreens");

        private static Sprite? _frameSprite;

        private readonly Button _button;
        private readonly List<Button> _column;
        private readonly bool _added;
        private readonly TextMeshProUGUI _label;
        private readonly Image _frame;
        private readonly Button.ButtonClickedEvent _click;

        // What the game's button was, to put back.
        private readonly Button.ButtonClickedEvent _oldClick;
        private readonly string _oldText;
        private readonly bool _oldInteractable;
        private readonly Navigation _oldNavigation;
        private readonly TextSize _oldSize;
        private readonly float _oldAlpha;

        public string Where { get; }

        private RadarsButton(Button button, List<Button> column, bool added, TextMeshProUGUI label, string where, UnityAction pressed)
        {
            _button = button;
            _column = column;
            _added = added;
            _label = label;
            Where = where;

            _oldClick = button.onClick;
            _oldText = label.text;
            _oldInteractable = button.interactable;
            _oldNavigation = button.navigation;
            _oldSize = new TextSize(label);
            _oldAlpha = label.alpha;

            // A fresh event, because the game's own one opens the screen that belongs to this place in the column.
            _click = new Button.ButtonClickedEvent();
            _click.AddListener(pressed);
            _click.AddListener(LetGo);
            button.onClick = _click;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            // Sized like a button the game labels itself, because a free one's "-" may have been set up differently.
            TextMeshProUGUI? neighbour = Neighbour(button, column);
            if (neighbour != null)
                new TextSize(neighbour).Give(label);
            Where += $", text {label.fontSize:0.#}" + (neighbour != null ? $" like {neighbour.text} {neighbour.fontSize:0.#}" : "");
            _frame = MakeFrame(button, label.color);
        }

        /// <summary>The label of the first other button in the column. The game fills the columns from the top.</summary>
        private static TextMeshProUGUI? Neighbour(Button button, List<Button> column)
        {
            foreach (Button other in column)
            {
                TextMeshProUGUI? label = other == null || other == button ? null : other.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                    return label;
            }
            return null;
        }

        /// <summary>Everything that decides how large a label is drawn.</summary>
        private readonly struct TextSize
        {
            private readonly bool _auto;
            private readonly float _size, _min, _max;

            public TextSize(TextMeshProUGUI label)
            {
                _auto = label.enableAutoSizing;
                _size = label.fontSize;
                _min = label.fontSizeMin;
                _max = label.fontSizeMax;
            }

            public void Give(TextMeshProUGUI label)
            {
                label.enableAutoSizing = _auto;
                label.fontSizeMin = _min;
                label.fontSizeMax = _max;
                label.fontSize = _size;
            }
        }

        public bool Alive => _button != null && _label != null && _frame != null;

        /// <summary>Returns null, with the reason, if the panel isn't built the way this expects.</summary>
        public static RadarsButton? Attach(VirtualMFD panel, UnityAction pressed, out string problem)
        {
            problem = "";
            var sides = new (string Name, List<Button> Buttons, List<MFDScreen> Screens)[]
            {
                ("left", LeftButtons(panel), LeftScreens(panel)),
                ("right", RightButtons(panel), RightScreens(panel))
            };
            foreach (var (name, buttons, screens) in sides)
            {
                if (buttons == null)
                    continue;
                // From the bottom, since mods that add screens fill the free places from the top.
                for (int i = buttons.Count - 1; i >= 0; i--)
                {
                    if (IsFree(buttons[i], i, screens, out TextMeshProUGUI? label))
                        return new RadarsButton(buttons[i], buttons, false, label!, $"free button {i + 1} of {buttons.Count}, {name} side", pressed);
                }
            }
            foreach (var (name, buttons, _) in sides)
            {
                if (buttons == null || buttons.Count < 2 || buttons[0] == null || buttons[1] == null || buttons[buttons.Count - 1] == null)
                    continue;
                Button? added = AddBelow(buttons, out TextMeshProUGUI? label);
                if (added != null)
                    return new RadarsButton(added, buttons, true, label!, $"new button below the {name} side", pressed);
            }
            problem = "no free side button, and none to copy";
            return null;
        }

        private static bool IsFree(Button button, int index, List<MFDScreen> screens, out TextMeshProUGUI? label)
        {
            label = null;
            if (button == null || (screens != null && index < screens.Count && screens[index] != null))
                return false;
            label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label == null)
                return false;
            string text = (label.text ?? "").Trim();
            return text.Length == 0 || text == "-";
        }

        private static Button? AddBelow(List<Button> buttons, out TextMeshProUGUI? label)
        {
            Button last = buttons[buttons.Count - 1];
            GameObject copy = Object.Instantiate(last.gameObject, last.transform.parent);
            copy.name = AddedName;
            var button = copy.GetComponent<Button>();
            label = copy.GetComponentInChildren<TextMeshProUGUI>(true);
            if (button == null || label == null)
            {
                Object.Destroy(copy);
                return null;
            }
            Vector2 step = ((RectTransform)buttons[1].transform).anchoredPosition - ((RectTransform)buttons[0].transform).anchoredPosition;
            ((RectTransform)copy.transform).anchoredPosition = ((RectTransform)last.transform).anchoredPosition + step;
            // In the game's own list it's shown and hidden with the others. A place at the end moves none of them.
            buttons.Add(button);
            return button;
        }

        private static Image MakeFrame(Button button, Color colour)
        {
            Transform old = button.transform.Find(FrameName);
            if (old != null)
                Object.Destroy(old.gameObject);
            var frame = new GameObject(FrameName, typeof(RectTransform)) { layer = button.gameObject.layer };
            var rect = (RectTransform)frame.transform;
            rect.SetParent(button.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image image = frame.AddComponent<Image>();
            if (_frameSprite == null)
                _frameSprite = Pictures.Make(RingArt.RenderFrame(), RingArt.FrameSize, RingArt.FrameLine);
            image.sprite = _frameSprite;
            image.type = Image.Type.Sliced;
            image.color = colour;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        /// <summary>A framed label means on, a faint one that the layer isn't available in this view.</summary>
        public void Show(bool on, bool available)
        {
            // The game can relabel its buttons, for example when the player gets into an aircraft.
            if (_label.text != Label)
                _label.text = Label;
            if (_button.onClick != _click)
                _button.onClick = _click;
            if (_button.interactable != available)
                _button.interactable = available;
            float alpha = available ? 1f : 0.35f;
            if (!Mathf.Approximately(_label.alpha, alpha))
                _label.alpha = alpha;
            bool framed = on && available;
            if (_frame.enabled != framed)
                _frame.enabled = framed;
        }

        /// <summary>A button that keeps the focus is pressed again by Enter, which also selects on the map.</summary>
        private void LetGo()
        {
            EventSystem events = EventSystem.current;
            if (events != null && _button != null && events.currentSelectedGameObject == _button.gameObject)
                events.SetSelectedGameObject(null);
        }

        public void Detach()
        {
            _click.RemoveAllListeners();
            if (_added)
            {
                _column.Remove(_button);
                if (_button != null)
                    Object.Destroy(_button.gameObject);
                return;
            }
            if (_frame != null)
                Object.Destroy(_frame.gameObject);
            if (_button != null)
            {
                _button.onClick = _oldClick;
                _button.interactable = _oldInteractable;
                _button.navigation = _oldNavigation;
            }
            if (_label != null)
            {
                _label.text = _oldText;
                _oldSize.Give(_label);
                _label.alpha = _oldAlpha;
            }
        }
    }
}
