using System;
using System.Collections.Generic;
using System.Text;

namespace CrewStations
{
    /// <summary>
    /// What the display at a seat shows, for everyone else aboard: the page, and what whoever sits there has picked on it. No
    /// picture, and nobody's position. Each PC draws the page itself, from what its own player's side knows. No game types, so
    /// all of it can be tested outside the game.
    /// </summary>
    internal sealed class SeatState
    {
        /// <summary>Another number when the bytes after it get another meaning. Everyone else then leaves the screen alone.</summary>
        private const byte Display = 0xD1, Others = 0xD2, Cockpit = 0xC1;

        /// <summary>How many locked targets are told, newest first, and how long a line of text may be.</summary>
        public const int MostLocked = 24, MostText = 60;

        /// <summary>The map can't be dragged further from the middle of the world than this, in metres.</summary>
        public const float MostAway = 200000f;

        /// <summary>
        /// It's one of the other seats and not the Alkyon's. That one is told as it always was, so that older versions go on
        /// reading it. A version before 0.15.0 takes no notice of these.
        /// </summary>
        public bool Other;

        /// <summary>For the other seats: the mouse is out there, so the keys on the glass are on.</summary>
        public bool Mouse;

        public bool Powered;
        public Page Page;

        /// <summary>The picture on the camera page, or None on any other.</summary>
        public Feeds Feed;

        /// <summary>That picture is of the pilot's targets, not of this seat's own.</summary>
        public bool Pilots;

        /// <summary>The contact in that picture, or 0.</summary>
        public uint Watched;

        /// <summary>CAM has nothing to show.</summary>
        public bool Refused;

        public MapMemory Map = new MapMemory();

        /// <summary>What this seat has locked, newest first, and what someone offers it, or 0.</summary>
        public List<uint> Locked = new List<uint>();
        public uint Offered;

        public int Sheet;

        /// <summary>The key pointed at and the one held down, or -1, and the button pointed at.</summary>
        public int Under = -1, Down = -1;
        public Act Act;

        /// <summary>The bottom line, in the words and units of whoever sits there.</summary>
        public Notice Note;

        /// <summary>What's on the list of targets, while that page is open or a second monitor has it.</summary>
        public ListState List = new ListState();

        /// <summary>
        /// There's a second monitor with that list. What's told without one is the same as before 0.17.0. A version before that
        /// takes a state with one for broken, and shows nothing.
        /// </summary>
        public bool Beside;

        /// <summary>Buttons that only the list of targets has are told with it. A version before 0.13.0 would take the whole state for broken.</summary>
        private static bool Known(Act act) => act <= Act.NextSheet;

        public byte[] Told()
        {
            var to = new List<byte>(64) { Other ? Others : Display };
            if (Other)
                to.Add((byte)(Mouse ? 1 : 0));
            void Number(uint value) => to.AddRange(new[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) });
            void Words(string? text)
            {
                string plain = text ?? "";
                int length = Math.Min(plain.Length, MostText);
                to.Add((byte)length);
                for (int i = 0; i < length; i++)
                    to.Add(plain[i] >= ' ' && plain[i] <= '~' ? (byte)plain[i] : (byte)'?');
            }
            to.Add((byte)((Powered ? 1 : 0) | (Pilots ? 2 : 0) | (Refused ? 4 : 0) | (Map.Follow ? 8 : 0) | (Map.Radars ? 16 : 0) | (Note.NoFeed ? 32 : 0) | (Beside ? 64 : 0) | (Note.Threat ? 128 : 0)));
            to.AddRange(new[] { (byte)Page, (byte)Feed, (byte)Math.Min(Sheet, 255), (byte)Map.Range, (byte)(Under + 1), (byte)(Down + 1), (byte)(Known(Act) ? Act : Act.None) });
            Number(Watched);
            // Following, the middle is wherever the aircraft is, and everyone aboard knows that.
            Number(Map.Follow ? 0u : (uint)(int)Math.Round(Map.X));
            Number(Map.Follow ? 0u : (uint)(int)Math.Round(Map.Z));
            Number(Map.Contact);
            Number(Offered);
            int locked = Math.Min(Locked.Count, MostLocked);
            to.Add((byte)locked);
            for (int i = 0; i < locked; i++)
                Number(Locked[i]);
            Words(Note.Text);
            Words(Note.Hint);
            if (Page == Page.Targets || Beside)
            {
                int rows = Math.Min(List.Rows.Count, Roster.Fit), pages = Math.Max(1, Math.Min(List.Pages, 255));
                to.AddRange(new[] { (byte)List.Filter, (byte)List.Under, (byte)Math.Max(0, Math.Min(List.Page, pages - 1)), (byte)pages });
                Number((uint)List.Place);
                Number((uint)List.Total);
                Number(List.Focus);
                Number(List.Hover);
                to.Add((byte)rows);
                for (int i = 0; i < rows; i++)
                    Number(List.Rows[i]);
            }
            return to.ToArray();
        }

        /// <summary>False for anything but exactly such a state. It comes from another PC, so nothing in it is taken for granted.</summary>
        public static bool TryRead(byte[]? told, out SeatState state)
        {
            SeatState read = state = new SeatState();
            if (told == null || told.Length < 1 || (told[0] != Display && told[0] != Others))
                return false;
            int at = 1;
            bool whole = true;
            read.Other = told[0] == Others;
            byte One()
            {
                if (at < told.Length)
                    return told[at++];
                whole = false;
                return 0;
            }
            uint Number() => (uint)(One() | One() << 8 | One() << 16 | One() << 24);
            string Words()
            {
                int length = One();
                if (length > MostText || at + length > told.Length)
                {
                    whole = false;
                    return "";
                }
                var text = new StringBuilder(length);
                for (int i = 0; i < length; i++)
                {
                    byte letter = One();
                    text.Append(letter >= ' ' && letter <= '~' ? (char)letter : '?');
                }
                return text.ToString();
            }
            int more = read.Other ? One() : 0, flags = One(), page = One(), feed = One();
            read.Mouse = more == 1;
            read.Powered = (flags & 1) != 0;
            read.Pilots = (flags & 2) != 0;
            read.Refused = (flags & 4) != 0;
            read.Map.Follow = (flags & 8) != 0;
            read.Map.Radars = (flags & 16) != 0;
            read.Beside = (flags & 64) != 0;
            read.Page = (Page)page;
            read.Feed = (Feeds)feed;
            read.Sheet = One();
            read.Map.Range = One();
            read.Under = One() - 1;
            read.Down = One() - 1;
            int act = One();
            read.Act = (Act)act;
            read.Watched = Number();
            read.Map.X = (int)Number();
            read.Map.Z = (int)Number();
            read.Map.Contact = Number();
            read.Offered = Number();
            int locked = One();
            for (int i = 0; i < locked && whole; i++)
                read.Locked.Add(Number());
            string text = Words(), hint = Words();
            // Versions before 0.20.0 neither send nor look at the last one. Then a missile is yellow here and not red.
            read.Note = new Notice(text, hint, (flags & 32) != 0, (flags & 128) != 0);
            if (page == (int)Page.Targets || read.Beside)
            {
                int filter = One(), under = One();
                read.List = new ListState { Filter = (Filter)filter, Under = (Act)under, Page = One(), Pages = One(), Place = (int)Math.Min(Number(), 9999u), Total = (int)Math.Min(Number(), 9999u), Focus = Number(), Hover = Number() };
                int rows = One();
                for (int i = 0; i < rows && whole; i++)
                    read.List.Rows.Add(Number());
                whole &= filter < 2 * (int)Filter.Locked && under <= (int)Act.UnlockAll && read.List.Page < read.List.Pages && rows <= Roster.Fit;
            }
            return whole && at == told.Length && page <= (int)Page.Targets && !(read.Beside && page == (int)Page.Targets) && more <= 1 && feed <= (int)Feeds.Target && !(read.Other && feed == (int)Feeds.Nose) && (page == (int)Page.Camera) == (feed != 0) && read.Map.Range < MapMemory.Ranges.Length
                   && read.Under < KeyCaps.Count && read.Down < KeyCaps.Count && act <= (int)Act.NextSheet && locked <= MostLocked
                   && Math.Abs(read.Map.X) <= MostAway && Math.Abs(read.Map.Z) <= MostAway;
        }

        /// <summary>The other thing that's told, by the pilot's PC: which of its pages the cockpit's own screen is on.</summary>
        public static byte[] Told(Showing page) => new[] { Cockpit, (byte)page };

        public static bool TryRead(byte[]? told, out Showing page)
        {
            page = told != null && told.Length == 2 ? (Showing)told[1] : Showing.Nothing;
            return told != null && told.Length == 2 && told[0] == Cockpit && told[1] <= (int)Showing.Landing;
        }

        /// <summary>For the log.</summary>
        public string Name() => !Powered ? "off" : Page == Page.Stock ? "the game's own picture" : Page == Page.Camera ? $"CAM, {(Feed == Feeds.Nose ? "nose" : Pilots ? "the pilot's target" : "this seat's own target")}" : Page.ToString();
    }
}
