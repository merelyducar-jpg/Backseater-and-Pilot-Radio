using System.Collections.Generic;
using System.Text.RegularExpressions;
using RadarsLayer;
using UnityEngine;
using UnityEngine.UI;

namespace CrewStations
{
    /// <summary>
    /// Reads what this player's own side knows, as SideMap has it, with the symbols of their own map. A contact that was lost
    /// stays where it was last reported. What the side doesn't know, this doesn't either.
    /// </summary>
    internal sealed class MapSource
    {
        private const int SymbolSize = 40, Cutting = 96;

        /// <summary>The ground is darker than on the game's map, to keep symbols and lettering readable on a lit screen.</summary>
        private const float Dim = 0.6f;

        private static readonly Regex Tags = new Regex("<[^>]*>", RegexOptions.CultureInvariant);

        private readonly Dictionary<Sprite, Symbol?> _symbols = new Dictionary<Sprite, Symbol?>();

        /// <summary>Each side's own colour, from symbols that this player hasn't picked. A picked one can look different on their map, and this page has its own marks for that.</summary>
        private readonly Dictionary<bool, Ink> _plain = new Dictionary<bool, Ink>();

        /// <summary>What the map calls each contact, until when that's good enough, and whether it's a known radar.</summary>
        private readonly Dictionary<uint, (float Until, string Name, string Code, bool Radar)> _names = new Dictionary<uint, (float, string, string, bool)>();

        /// <param name="locked">What whoever sits at the display has locked, and what they're offered, or 0.</param>
        /// <param name="locks">Everything that's locked aboard, as whoever sits at the display sees it.</param>
        /// <param name="named">Every contact also gets its name and what it takes to sort it, for a list.</param>
        /// <returns>Null without a map of this player's own side.</returns>
        public MapView? Read(Aircraft aircraft, MapMemory memory, List<Threat> warned, List<uint> locked, uint offered, Locks locks, bool named = false)
        {
            GameView view = GameView.Read();
            // RADARS' own rule for whose map may be looked at. Its rule for the rings in a crew seat is this player's choice here.
            if (view.Map is null || view.Side is null || !Rules.MayShow(view.View, true) || view.Map.mapDisplayFactor <= 0f)
                return null;
            GlobalPosition own = aircraft.GlobalPosition();
            Vector3 nose = aircraft.transform.forward;
            if (memory.Follow)
            {
                memory.X = own.x;
                memory.Z = own.z;
            }
            var read = new MapView
            {
                East = memory.X, North = memory.Z, Metres = memory.Metres, Ruler = memory.Ruler, Follow = memory.Follow, Radars = memory.Radars, Picked = memory.Contact,
                OwnEast = own.x, OwnNorth = own.z, Heading = Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg,
                Range = Reading.Of(UnitConverter.DistanceReading(memory.Metres)), RulerRange = Reading.Of(UnitConverter.DistanceReading(memory.Ruler)),
            };
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            List<Unit>? picked = hud != null && hud.aircraft == aircraft ? hud.GetTargetList() : null;
            int cut = 0, asked = 0;
            foreach (Known one in SideMap.Read(view, aircraft))
            {
                Unit unit = one.Unit;
                Image? image = one.Icon == null ? null : one.Icon.iconImage;
                Sprite? sprite = image == null || image.sprite == null ? unit.definition.mapIcon : image.sprite;
                if (sprite == null)
                    continue;
                bool hostile = one.Hostile;
                Track track = one.Track;
                uint id = one.Id;
                Ink ink = image != null ? InkOf(image.color) : _plain.TryGetValue(hostile, out Ink usual) ? usual : hostile ? new Ink(235, 70, 60) : new Ink(90, 165, 255);
                // One that the map leaves out can be see-through there.
                if (!one.Drawn)
                    ink = new Ink(ink.R, ink.G, ink.B, 255);
                if (one.Drawn && unit.NetworkHQ != null && !(unit is Missile))
                {
                    if (picked == null || !picked.Contains(unit))
                        _plain[hostile] = ink;
                    else if (_plain.TryGetValue(hostile, out Ink side))
                        ink = new Ink(side.R, side.G, side.B, ink.A);
                }
                var mark = new Mark
                {
                    Id = id, Hostile = hostile, East = one.East, North = one.North, Turn = one.Turn, Symbol = Of(sprite, ref cut), Ink = ink,
                    Remembered = track == Track.Remembered, Ring = memory.Radars ? RingOf(unit, hostile, track) : Ring.None,
                    Locked = locked.Contains(id), By = locks.By(id), Place = locks.PlaceOf(id), Offered = offered != 0 && id == offered,
                    Danger = warned.Exists(threat => threat.Id == id) ? Danger.Incoming : unit is Missile && track == Track.Observed ? Danger.Seen : Danger.None,
                };
                if (named)
                    Sort(ref mark, one, ref asked);
                read.Marks.Add(mark);
                if (id == memory.Contact)
                {
                    read.Contact = Words(one);
                    read.Far = Reading.Of(UnitConverter.DistanceReading(new Vector2(one.East - own.x, one.North - own.z).magnitude));
                }
            }
            if (memory.Contact != 0 && read.Contact.Length == 0)
                read.Contact = "NOT ON THE MAP NOW";
            return read;
        }

        /// <summary>Fills in the rest for the specialist. The map puts its words together anew each time it's asked, so it's asked for a few of them at a time.</summary>
        private void Sort(ref Mark mark, in Known one, ref int asked)
        {
            UnitDefinition type = one.Unit.definition;
            mark.Kind = one.Unit is Missile ? Kind.Missile : type is AircraftDefinition ? Kind.Aircraft : type is ShipDefinition ? Kind.Ship : type is BuildingDefinition ? Kind.Building : Kind.Ground;
            float now = Time.unscaledTime;
            if (one.Hostile && asked < 10 && (!_names.TryGetValue(mark.Id, out (float Until, string, string, bool) known) || now >= known.Until))
            {
                asked++;
                string words = Words(one);
                bool missile = mark.Kind == Kind.Missile;
                string code = Codes.Of(words, type.unitName, type.code, mark.Id);
                _names[mark.Id] = (now + 2f, words, missile && code == "CONTACT " + mark.Id ? "MSL " + mark.Id : code, !missile && KnownRadar.Is(UnitTypes.Of(type), words, type.unitName));
            }
            if (_names.TryGetValue(mark.Id, out (float, string Name, string Code, bool Radar) told))
                (mark.Name, mark.Code, mark.HasRadar) = (told.Name, told.Code, told.Radar);
        }

        /// <summary>One contact in words, and how far off this player's own map has it.</summary>
        public (string Name, Reading Far) Told(Aircraft aircraft, uint id)
        {
            if (!SideMap.TryFind(GameView.Read(), id, out Known one))
                return ("NOT ON THE MAP NOW", default);
            GlobalPosition own = aircraft.GlobalPosition();
            return (Words(one), Reading.Of(UnitConverter.DistanceReading(new Vector2(one.East - own.x, one.North - own.z).magnitude)));
        }

        /// <summary>What the line about an offer calls its target, by this player's own map. Nothing when it isn't on there, and then there's no line.</summary>
        public static string Named(uint id) =>
            SideMap.TryFind(GameView.Read(), id, out Known one) ? Codes.Of(Words(one), one.Unit.definition.unitName, one.Unit.definition.code, id) : "";

        /// <summary>The contact whose symbol is there, or 0. A hostile one before any other.</summary>
        /// <param name="on">Where the page has its map, if it isn't the Alkyon's.</param>
        public static uint At(MapView view, float x, float y, Field? on = null)
        {
            Field field = on ?? Pages.MapField;
            return MapPick.At(view.Marks, x, y, field.X, field.Y, view.East, view.North, field.PixelsPerMetre(view.Metres));
        }

        /// <summary>
        /// Locks a hostile contact for this crew member, or lets it go, with the call the game's own target key ends in.
        /// It's their own list. Sending one of those to the pilot stays with the crew system's number keys.
        /// </summary>
        /// <returns>What happened, for the log, and what the display says about it. A lock needs no words: it has its own marks.</returns>
        public (string Happened, string Say) Lock(uint id, Aircraft aircraft)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            GameView view = GameView.Read();
            if (!SideMap.TryFind(view, id, out Known one))
                return ("our side has lost it, nothing locked", "CONTACT GONE");
            Unit unit = one.Unit;
            if (view.Side is null || hud == null || hud.aircraft != aircraft || BootHandler.IsBooting)
                return ("the targeting isn't ready, nothing locked", "CAN'T LOCK NOW");
            if (!one.Hostile)
                return unit.NetworkHQ == null ? ("it belongs to no side, nothing locked", "NEUTRAL, NOT LOCKED") : ("it's on our own side, nothing locked", "FRIENDLY, NOT LOCKED");
            if (hud.IsTargetSelected(unit))
            {
                hud.DeSelectUnit(unit);
                return ("let go on this seat's own list", "");
            }
            // As the missile key has it: the game's own target key only picks what has a marker on the HUD.
            if (unit is Missile && !hud.MarkerExists(unit))
                return ("it has no marker on the HUD, nothing locked", "CAN'T LOCK IT YET");
            hud.SelectUnit(unit);
            return hud.IsTargetSelected(unit) ? ("locked on this seat's own list", "") : ("the game refused, nothing locked", "CAN'T LOCK NOW");
        }

        /// <summary>Lets go of everything on this crew member's own list, as if they had done it one by one. The pilot's isn't touched.</summary>
        /// <returns>How many there were, or -1 while the targeting isn't ready.</returns>
        public static int Clear(Aircraft aircraft)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft != aircraft || BootHandler.IsBooting)
                return -1;
            int count = 0;
            foreach (Unit unit in new List<Unit>(hud.GetTargetList()))
            {
                if (unit == null || !hud.IsTargetSelected(unit))
                    continue;
                hud.DeSelectUnit(unit);
                count++;
            }
            return count;
        }

        /// <summary>The ground of the same view, in the page's pixels, for under the page.</summary>
        /// <param name="on">Where the page has its map, if it isn't the Alkyon's.</param>
        public static void Ground(MapView view, Field? on = null)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            Image? image = map == null || map.mapImage == null ? null : map.mapImage.GetComponent<Image>();
            if (image == null || image.sprite == null || map!.mapDimension <= 0f)
                return;
            // The picture is the whole map, with the middle of the world in its middle.
            Vector2 size = image.rectTransform.sizeDelta * (map.mapDimension / 900f);
            Field field = on ?? Pages.MapField;
            float scale = field.PixelsPerMetre(view.Metres);
            (Sprite sprite, Color colour) = (image.sprite, image.color);
            const float bright = 1f;
            if (sprite == null)
                return;
            Rect part = sprite.textureRect;
            Texture sheet = sprite.texture;
            var where = new Rect(field.X + (-size.x / 2f - view.East) * scale, field.Y - (size.y / 2f - view.North) * scale, size.x * scale, size.y * scale);
            Glass.Draw(where, sheet, On(sprite), new Color(colour.r * bright, colour.g * bright, colour.b * bright, colour.a));
        }

        private static Ring RingOf(Unit unit, bool hostile, Track track)
        {
            TypeFacts type = UnitTypes.Of(unit.definition);
            return Rules.RingFor(Rules.Judge(type, false, false), hostile, true, track, track == Track.None && Contacts.Standing(unit, type));
        }

        /// <summary>The first line of what the game's own map says about it.</summary>
        private static string Words(in Known of)
        {
            string line = "";
            foreach (string one in Tags.Replace((of.Icon == null ? of.Unit.definition.unitName : of.Icon.GetInfoText()) ?? "", "").Split('\n'))
                if ((line = one.Trim()).Length > 0)
                    break;
            return Letters.Plain(line, "CONTACT", 28);
        }

        /// <summary>Where a sprite is on its sheet, in parts of the whole.</summary>
        private static Rect On(Sprite sprite)
        {
            Rect at = sprite.textureRect;
            Vector2 one = sprite.texture.texelSize;
            return Rect.MinMaxRect(at.xMin * one.x, at.yMin * one.y, at.xMax * one.x, at.yMax * one.y);
        }

        private static Ink InkOf(Color32 colour) => new Ink(colour.r, colour.g, colour.b, colour.a);

        /// <summary>Cut from the game's picture the first time it's needed, two at most each time, because reading one back makes the game wait.</summary>
        private Symbol? Of(Sprite sprite, ref int cut)
        {
            if (_symbols.TryGetValue(sprite, out Symbol? made) || cut >= 2)
                return made;
            cut++;
            Texture sheet = sprite.texture;
            Rect part = sprite.textureRect;
            RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Cutting, Cutting, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var copy = new Texture2D(Cutting, Cutting, TextureFormat.RGBA32, false);
            try
            {
                Rect cutout = On(sprite);
                Graphics.Blit(sheet, small, cutout.size, cutout.position);
                RenderTexture.active = small;
                copy.ReadPixels(new Rect(0f, 0f, Cutting, Cutting), 0, 0, false);
                made = Symbol.Cut(copy.GetRawTextureData(), Cutting, part.width, part.height, SymbolSize);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(small);
                Object.Destroy(copy);
            }
            return _symbols[sprite] = made;
        }
    }
}
