using System;
using System.Collections.Generic;
using System.Linq;
using CrewStations;

namespace CrewCore
{
    /// <summary>What a click in the crew window can be on.</summary>
    internal enum On : byte { None, Job, Seat, Split, Yes, No, Join, Leave, Remove, Close, Radio, Allow, Invite, Guest, Back }

    /// <summary>A place in the window that can be clicked, or have a job dropped on it.</summary>
    internal readonly struct Spot
    {
        public readonly On What;
        public readonly byte Seat, Job;
        public readonly uint Id;
        public readonly float X, Y, Wide, High;

        public Spot(On what, float x, float y, float wide, float high, byte seat = 0, byte job = 0, uint id = 0) { What = what; X = x; Y = y; Wide = wide; High = high; Seat = seat; Job = job; Id = id; }

        public bool Has(float x, float y) => x >= X && y >= Y && x < X + Wide && y < Y + High;
        public bool Same(Spot other) => What == other.What && Seat == other.Seat && Job == other.Job && Id == other.Id;
    }

    internal sealed class SeatCard
    {
        public byte Seat;
        public string Name = "", Who = "";
        public bool Me, Taken, Open = true;
        /// <summary>They can be heard on the radio or the intercom right now.</summary>
        public bool Talks;
        public List<Fitted> Jobs = new List<Fitted>();
        /// <summary>Jobs that whoever sits here has asked for.</summary>
        public List<Fitted> Wants = new List<Fitted>();
        /// <summary>Who's invited to this seat, while nobody sits here.</summary>
        public List<(uint Id, string Name)> Invited = new List<(uint, string)>();
    }

    internal struct JoinRow { public uint Aircraft; public string Pilot, Type, Seats; public bool Can, Asked, Invited; public string Why; }

    /// <summary>Somebody on this side who could be invited, or why they can't.</summary>
    internal struct GuestRow { public uint Id; public string Name, Why; public bool Can, Invited; }

    /// <summary>Everything the window shows, as plain values.</summary>
    internal sealed class BoardView
    {
        public string Title = "", Hint = "", Trouble = "", Asks = "", Keys = "", Note = "";
        /// <summary>What <see cref="Asks"/> is about, so a yes is never taken for another question than the one it was read next to: a player who wants aboard, or 0 and the seat that wants something.</summary>
        public (uint Who, byte Seat, byte Job) Asked;
        /// <summary>There's a radio on this PC, whether it's out, and who talks on it now.</summary>
        public bool Radio, RadioOut;
        public string OnAir = "";
        /// <summary>What the host allows, and whether that's this player, who can change it here.</summary>
        public Allow Allowed;
        public bool Hosts;
        public bool Pilot, Crewed, Tandem, Rotor;
        public Split? Dealt;
        public List<SeatCard> Seats = new List<SeatCard>();
        public List<JoinRow> Rows = new List<JoinRow>();
        /// <summary>This pilot can invite somebody now.</summary>
        public bool Invites;
        /// <summary>The seat that somebody is being picked for, by its name. Then there's the list of players instead of the aircraft.</summary>
        public string InviteTo = "";
        public List<GuestRow> Guests = new List<GuestRow>();
        /// <summary>The job that's being dragged, and where the pointer is.</summary>
        public Fitted? Held;
        public Spot Over;
        public float X, Y;
    }

    /// <summary>
    /// The crew window: a plan of the aircraft with its seats, and each job on whoever runs it. Drawn in the look of the game's
    /// own screens, with everything from <see cref="Look"/>. No game types, so it's drawn and checked without the game.
    /// </summary>
    internal static class BoardPage
    {
        public const int Width = 1280, Height = 720, MostRows = 10;
        private const float Head = 44f, Foot = 66f, CardWide = 360f, ChipHigh = 34f, Margin = 32f;

        public static void Draw(Painter p, BoardView v, List<Spot> spots)
        {
            p.Clear(Look.Back);
            Look.Frame(p, 0f, 0f, Width, Height, 2f, Look.Line);
            p.Fill(0f, Head, Width, 1.6f, Look.Line);
            p.Fill(16f, 7f, 92f, 30f, Look.Green);
            p.Text("CREW", 62f, 22f, 20f, Look.Back, Align.Middle);
            float edge = v.Radio ? Width - 156f : Width - 62f;
            p.Text(v.Title, 126f, 22f, 20f, Look.Green, Align.Left, 570f);
            p.Text(v.Hint, edge, 22f, 17f, Look.Soft, Align.Right, edge - 710f);
            if (v.Radio)
                Key(p, v, spots, new Spot(On.Radio, Width - 144f, 8f, 90f, 28f), "RADIO", Does.Page, v.RadioOut, 17f);
            Key(p, v, spots, new Spot(On.Close, Width - 46f, 8f, 30f, 28f), "X", Does.Stop, false, 18f);
            if (v.Trouble.Length > 0)
            {
                p.Text(v.Trouble, Width / 2f, Height / 2f, 28f, Look.Yellow, Align.Middle, Width - 120f);
                Say(p, v);
                return;
            }
            if (v.InviteTo.Length > 0)
            {
                Guests(p, v, spots);
                Say(p, v);
                return;
            }
            if (v.Crewed)
                Aircraft(p, v, spots);
            else
                Join(p, v, spots);
            // Under the aircraft, or on the bottom line beside a list that can go all the way down.
            if (v.OnAir.Length > 0 && v.Crewed)
                p.Text(v.OnAir, Width / 2f, Height - Foot - 72f, 18f, Look.White, Align.Middle, Width - 2f * (Margin + CardWide) - 40f);
            else if (v.OnAir.Length > 0)
                p.Text(v.OnAir, Margin, Height - Foot + 32f, 18f, Look.White, Align.Left, 480f);
            // In the middle between the cards, where a word to the player goes too, and then that comes first.
            if (!v.Crewed)
                Rules(p, v, spots, Width - Margin - RulesWide, Height - Foot + 16f);
            else if (v.Note.Length == 0)
                Rules(p, v, spots, (Width - RulesWide) / 2f, Height - Foot - 50f);
            Say(p, v);
        }

        private const float RulesWide = 448f;

        /// <summary>What the host allows: for them two switches, and for everybody else what they are at.</summary>
        private static void Rules(Painter p, BoardView v, List<Spot> spots, float x, float y)
        {
            const float gap = 12f, wide = (RulesWide - gap) / 2f, high = 34f;
            if (!v.Hosts)
            {
                p.Text("HOST: " + string.Join(", ", Array.ConvertAll(Allowance.All, one => Allowance.Said(v.Allowed, one.What, one.Name))), x + RulesWide / 2f, y + high / 2f, 16f, Look.Soft, Align.Middle, RulesWide);
                return;
            }
            for (int i = 0; i < Allowance.All.Length; i++)
                Key(p, v, spots, new Spot(On.Allow, x + i * (wide + gap), y, wide, high, job: (byte)Allowance.All[i].What), Allowance.Said(v.Allowed, Allowance.All[i].What, Allowance.All[i].Name), Does.Page, v.Allowed.Has(Allowance.All[i].What), 17f);
        }

        /// <summary>What was just told to the player.</summary>
        private static void Say(Painter p, BoardView v)
        {
            if (v.Note.Length == 0)
                return;
            float wide = Math.Min(Width - 80f, 40f + v.Note.Length * 12f);
            p.Fill((Width - wide) / 2f, Height - Foot - 54f, wide, 38f, Look.Back);
            Look.Frame(p, (Width - wide) / 2f, Height - Foot - 54f, wide, 38f, 1.6f, Look.Yellow);
            p.Text(v.Note, Width / 2f, Height - Foot - 35f, 19f, Look.Yellow, Align.Middle, wide - 20f);
        }

        // ---- Which aircraft to join ----

        private static void Join(Painter p, BoardView v, List<Spot> spots)
        {
            const float top = 74f, high = 52f;
            if (v.Rows.Count == 0)
            {
                p.Text("NOBODY TO FLY WITH YET", Width / 2f, Height / 2f - 20f, 28f, Look.Green, Align.Middle);
                p.Text("A TEAMMATE HAS TO SPAWN AN AIRCRAFT WITH MORE THAN ONE SEAT", Width / 2f, Height / 2f + 22f, 18f, Look.Soft, Align.Middle, Width - 100f);
                return;
            }
            p.Text("PILOT", Margin, top, 16f, Look.Soft);
            p.Text("AIRCRAFT", 440f, top, 16f, Look.Soft);
            p.Text("SEATS", 760f, top, 16f, Look.Soft);
            for (int i = 0; i < Math.Min(v.Rows.Count, MostRows); i++)
            {
                JoinRow row = v.Rows[i];
                float y = top + 20f + i * high;
                p.Fill(Margin, y + high - 2f, Width - 2f * Margin, 1f, Look.Pane);
                p.Text(row.Pilot, Margin, y + 25f, 22f, Look.Green, Align.Left, 380f);
                p.Text(row.Type, 440f, y + 25f, 20f, Look.Green, Align.Left, 300f);
                p.Text(row.Invited ? "INVITES YOU" : row.Seats, 760f, y + 25f, 20f, row.Invited ? Look.Yellow : Look.Soft, Align.Left, 160f);
                if (row.Invited)
                {
                    Key(p, v, spots, new Spot(On.No, Width - Margin - 70f, y + 7f, 70f, 36f, id: row.Aircraft), "NO", Does.Stop, false, 18f);
                    Key(p, v, spots, new Spot(On.Yes, Width - Margin - 230f, y + 7f, 150f, 36f, id: row.Aircraft), "COME ABOARD", Does.Act, false, 18f);
                }
                else if (row.Can || row.Asked)
                    Key(p, v, spots, new Spot(On.Join, Width - Margin - 230f, y + 7f, 230f, 36f, id: row.Aircraft), row.Asked ? "ASKED. TAKE BACK" : "ASK TO JOIN", Does.Act, row.Asked, 18f);
                else
                    p.Text(row.Why, Width - Margin, y + 25f, 17f, Look.Grey, Align.Right, 330f);
            }
            if (v.Rows.Count > MostRows)
                p.Text($"AND {v.Rows.Count - MostRows} MORE", Width / 2f, Height - Foot + 32f, 17f, Look.Soft, Align.Middle);
        }

        // ---- Whom to invite ----

        private static void Guests(Painter p, BoardView v, List<Spot> spots)
        {
            const float top = 74f, high = 52f;
            if (v.Guests.Count == 0)
            {
                p.Text("NOBODY TO INVITE YET", Width / 2f, Height / 2f - 20f, 28f, Look.Green, Align.Middle);
                p.Text("NOBODY ELSE IS ON YOUR SIDE", Width / 2f, Height / 2f + 22f, 18f, Look.Soft, Align.Middle, Width - 100f);
            }
            else
                p.Text("PLAYERS ON YOUR SIDE", Margin, top, 16f, Look.Soft);
            for (int i = 0; i < Math.Min(v.Guests.Count, MostRows); i++)
            {
                GuestRow row = v.Guests[i];
                float y = top + 20f + i * high;
                p.Fill(Margin, y + high - 2f, Width - 2f * Margin, 1f, Look.Pane);
                p.Text(row.Name, Margin, y + 25f, 22f, row.Can || row.Invited ? Look.Green : Look.Grey, Align.Left, 560f);
                if (row.Can || row.Invited)
                    Key(p, v, spots, new Spot(On.Guest, Width - Margin - 170f, y + 7f, 170f, 36f, id: row.Id), row.Invited ? "REVOKE" : "INVITE", row.Invited ? Does.Stop : Does.Act, false, 18f);
                else
                    p.Text(row.Why, Width - Margin, y + 25f, 17f, Look.Grey, Align.Right, 480f);
            }
            p.Fill(0f, Height - Foot, Width, 1.6f, Look.Line);
            Key(p, v, spots, new Spot(On.Back, 20f, Height - Foot + 14f, 230f, 38f), "BACK TO THE AIRCRAFT", Does.Page, false, 18f);
            if (v.Guests.Count > MostRows)
                p.Text($"AND {v.Guests.Count - MostRows} MORE", Width / 2f, Height - Foot + 33f, 17f, Look.Soft, Align.Middle);
        }

        // ---- The aircraft ----

        /// <summary>Where the cards go: the pilot on the left, the next one on the right, and the back row below, further down if somebody in front has much to do, and further up if they have much to do themselves.</summary>
        internal static (float X, float Y)[] CardsAt(List<SeatCard> cards)
        {
            var places = new (float X, float Y)[Math.Min(cards.Count, 4)];
            for (int i = 0; i < places.Length; i++)
                places[i] = (i % 2 == 0 ? Margin : Width - Margin - CardWide, i < 2 ? 68f
                    : Math.Max(places[i - 2].Y + Chips(cards[i - 2]).High + 16f, Math.Min(340f, Height - Foot - 10f - Chips(cards[i]).High)));
            return places;
        }

        /// <summary>A card's jobs, each at its place in the card, and how high the card has to be for them.</summary>
        private static (List<(Fitted Job, bool Wanted, float X, float Y, float Wide)> All, float High) Chips(SeatCard card)
        {
            const float room = CardWide - 28f;
            var chips = new List<(Fitted, bool, float, float, float)>();
            float x = 0f, y = 46f;
            foreach ((Fitted job, bool wanted) in card.Jobs.Select(job => (job, false)).Concat(card.Wants.Select(job => (job, true))))
            {
                float wide = ChipWide(job.Name, wanted);
                if (x > 0f && x + wide > room + 0.5f)
                {
                    x = 0f;
                    y += ChipHigh + 8f;
                }
                chips.Add((job, wanted, x + 14f, y, wide));
                x += wide + 8f;
            }
            return (chips, Math.Max(92f, y + (chips.Count == 0 ? 34f : ChipHigh + 14f)));
        }

        /// <summary>Where a seat is on the plan.</summary>
        internal static (float X, float Y) SeatAt(int place, bool tandem) =>
            tandem ? (Width / 2f, 150f + place * 46f) : (Width / 2f + (place % 2 == 0 ? -15f : 15f), 154f + place / 2 * 52f);

        private static void Aircraft(Painter p, BoardView v, List<Spot> spots)
        {
            Plan(p, v.Rotor);
            (float X, float Y)[] cards = CardsAt(v.Seats);
            // Lines first, so the cards and dots lie on top.
            for (int i = 0; i < Math.Min(v.Seats.Count, 4); i++)
            {
                (float X, float Y) card = cards[i], seat = SeatAt(i, v.Tandem);
                float edge = i % 2 == 0 ? card.X + CardWide : card.X, y = Math.Max(card.Y + 22f, Math.Min(seat.Y, card.Y + 90f)), turn = i % 2 == 0 ? edge + 28f : edge - 28f;
                Ink line = v.Seats[i].Taken ? Look.Soft : Look.Off;
                p.Path(2f, line, edge, y, turn, y, turn, seat.Y, seat.X, seat.Y);
            }
            for (int i = 0; i < Math.Min(v.Seats.Count, 4); i++)
            {
                (float x, float y) = SeatAt(i, v.Tandem);
                p.Disc(x, y, 11f, Look.Back);
                if (v.Seats[i].Taken)
                    p.Disc(x, y, 9f, v.Seats[i].Me ? Look.White : Look.Green);
                else
                    p.Ring(x, y, 8f, 2f, Look.Off);
                Card(p, v, v.Seats[i], cards[i], spots);
            }
            p.Fill(0f, Height - Foot, Width, 1.6f, Look.Line);
            float at = 20f, low = Height - Foot + 14f;
            if (v.Pilot)
            {
                foreach ((Split split, string name, float wide) in new[] { (Split.Pilot, "PILOT HAS ALL", 172f), (Split.Crew, "CREW FIGHTS", 156f), (Split.Even, "EVEN SPLIT", 142f) })
                {
                    Key(p, v, spots, new Spot(On.Split, at, low, wide, 38f, job: (byte)split), name, Does.Page, v.Dealt == split, 18f);
                    at += wide + 12f;
                }
                if (v.Asks.Length > 0)
                {
                    Key(p, v, spots, new Spot(On.No, Width - 20f - 82f, low, 82f, 38f, v.Asked.Seat, v.Asked.Job, v.Asked.Who), "NO", Does.Stop, false, 18f);
                    Key(p, v, spots, new Spot(On.Yes, Width - 20f - 82f - 94f, low, 82f, 38f, v.Asked.Seat, v.Asked.Job, v.Asked.Who), "YES", Does.Act, false, 18f);
                    p.Text(v.Asks, Width - 212f, low + 19f, 19f, Look.Yellow, Align.Right, Width - 212f - at - 10f);
                }
            }
            else
                Key(p, v, spots, new Spot(On.Leave, at, low, 230f, 38f), "LEAVE THE AIRCRAFT", Does.Stop, false, 18f);
            if (v.Keys.Length > 0 && v.Asks.Length == 0)
                p.Text(v.Keys, Width - 20f, low + 19f, 17f, Look.Soft, Align.Right, 640f);
            if (v.Held is Fitted held)
                Chip(p, held.Name, v.X - 40f, v.Y - ChipHigh / 2f, false, true, true);
        }

        private static void Card(Painter p, BoardView v, SeatCard card, (float X, float Y) at, List<Spot> spots)
        {
            float left = at.X + 14f, right = at.X + CardWide - 14f;
            (List<(Fitted Job, bool Wanted, float X, float Y, float Wide)> chips, float high) = Chips(card);
            // Nobody can be given a job in an empty seat, so that doesn't light up.
            bool target = v.Held != null && card.Taken && v.Over.What == On.Seat && v.Over.Seat == card.Seat;
            p.Fill(at.X, at.Y, CardWide, high, target ? Look.Pane : Look.Back);
            Look.Frame(p, at.X, at.Y, CardWide, high, target || card.Me ? 2f : 1.6f, target ? Look.White : card.Me ? Look.Green : card.Taken ? Look.Line : Look.Off);
            float named = p.Text(card.Name, left, at.Y + 23f, 21f, card.Taken ? Look.Green : Look.Grey, Align.Left, 170f);
            bool remove = v.Pilot && card.Taken && card.Seat > 0;
            float until = right - (remove ? 38f : 0f);
            if (card.Talks)
            {
                Meter(p, left + named + 12f, at.Y + 23f);
                named += 30f;
            }
            p.Text(card.Me ? "YOU" : card.Taken ? card.Who : card.Open ? "FREE" : "CLOSED", until, at.Y + 23f, 18f, card.Taken ? Look.Soft : Look.Grey, Align.Right, Math.Min(150f, until - left - named - 10f));
            // What's on top comes first when it's looked up from the end.
            spots.Add(new Spot(On.Seat, at.X, at.Y, CardWide, high, card.Seat));
            if (remove)
                Key(p, v, spots, new Spot(On.Remove, right - 28f, at.Y + 9f, 28f, 26f, card.Seat), "X", Does.Stop, false, 16f);
            if (!card.Taken && v.Pilot && card.Invited.Count > 0)
            {
                (uint id, string name) = card.Invited[card.Invited.Count - 1];
                string more = card.Invited.Count > 1 ? $" AND {card.Invited.Count - 1} MORE" : "";
                Key(p, v, spots, new Spot(On.Guest, right - 28f, at.Y + 50f, 28f, 26f, id: id), "X", Does.Stop, false, 16f);
                p.Text(name + more + (more.Length > 0 ? " ARE INVITED" : " IS INVITED"), left, at.Y + 63f, 16f, Look.Yellow, Align.Left, CardWide - 28f - 40f);
            }
            else if (!card.Taken && v.Pilot && v.Invites)
                Key(p, v, spots, new Spot(On.Invite, left, at.Y + 46f, 170f, 32f, card.Seat), "INVITE A FRIEND", Does.Act, false, 17f);
            else if (chips.Count == 0)
                p.Text(card.Taken ? "NOTHING TO DO YET" : !v.Pilot && card.Open ? "CLICK TO SIT HERE" : "", left, at.Y + 62f, 16f, Look.Grey, Align.Left, CardWide - 28f);
            foreach ((Fitted job, bool wanted, float x, float y, float wide) in chips)
            {
                var spot = new Spot(On.Job, at.X + x, at.Y + y, wide, ChipHigh, card.Seat, job.Id);
                spots.Add(spot);
                bool gone = v.Held is Fitted held && held.Id == job.Id && !wanted;
                Chip(p, wanted ? job.Name + " ?" : job.Name, spot.X, spot.Y, !wanted && !gone, v.Held == null && v.Over.Same(spot), false, wanted);
            }
        }

        /// <summary>Three bars, as on a level meter: somebody is talking.</summary>
        private static void Meter(Painter p, float x, float middle)
        {
            for (int i = 0; i < 3; i++)
            {
                float high = i == 1 ? 18f : 10f;
                p.Fill(x + i * 6f, middle - high / 2f, 3.4f, high, Look.White);
            }
        }

        internal static float ChipWide(string name, bool wanted) => Math.Min(CardWide - 28f, 24f + name.Length * 10.6f + (wanted ? 20f : 0f));

        private static void Chip(Painter p, string name, float x, float y, bool full, bool over, bool held, bool wanted = false)
        {
            float wide = held || !wanted ? ChipWide(name, false) : Math.Min(CardWide - 28f, 24f + name.Length * 10.6f);
            p.Fill(x, y, wide, ChipHigh, full && !over ? Look.Green : held ? Look.Pane : Look.Back);
            Look.Frame(p, x, y, wide, ChipHigh, over || held ? 2f : 1.6f, over || held ? Look.White : wanted ? Look.Yellow : full ? Look.Green : Look.Off);
            p.Text(name, x + wide / 2f, y + ChipHigh / 2f, 17f, over || held ? Look.White : full ? Look.Back : wanted ? Look.Yellow : Look.Off, Align.Middle, wide - 12f);
        }

        private static void Key(Painter p, BoardView v, List<Spot> spots, Spot spot, string text, Does kind, bool on, float size)
        {
            Look.Button(p, text, (spot.X, spot.Y, spot.Wide, spot.High), size, kind, on, v.Held == null && v.Over.Same(spot));
            spots.Add(spot);
        }

        private static readonly Ink Dark = new Ink(0, 34, 0);

        /// <summary>The right half of a shape, and the left one after it.</summary>
        private static float[] Mirrored(float middle, float[] half)
        {
            var all = new List<float>();
            for (int i = 0; i < half.Length; i += 2)
                all.AddRange(new[] { middle + half[i], half[i + 1] });
            for (int i = half.Length - 2; i >= 0; i -= 2)
                if (half[i] != 0f)
                    all.AddRange(new[] { middle - half[i], half[i + 1] });
            return all.ToArray();
        }

        /// <summary>A plan of an aircraft seen from above. Our own drawing, and the same for every type but for the rotor.</summary>
        private static void Plan(Painter p, bool rotor)
        {
            const float x = Width / 2f;
            float[] half = rotor
                ? new[] { 0f, 92f, 24f, 104f, 34f, 140f, 36f, 250f, 78f, 262f, 78f, 284f, 34f, 290f, 22f, 330f, 8f, 350f, 7f, 510f, 44f, 520f, 44f, 540f, 6f, 545f, 0f, 560f }
                : new[] { 0f, 86f, 18f, 104f, 28f, 146f, 30f, 200f, 30f, 268f, 214f, 376f, 214f, 402f, 30f, 360f, 26f, 462f, 92f, 512f, 92f, 530f, 0f, 510f };
            var all = new List<float>(Mirrored(x, half));
            // The painter only fills shapes without a corner that points inwards, so it's done in three.
            foreach (float[] part in rotor
                ? new[] { new[] { 0f, 92f, 24f, 104f, 34f, 140f, 36f, 250f, 34f, 290f, 22f, 330f, 8f, 350f }, new[] { 7f, 350f, 6f, 545f }, new[] { 44f, 520f, 44f, 540f } }
                : new[] { new[] { 0f, 86f, 18f, 104f, 28f, 146f, 30f, 200f, 30f, 360f, 26f, 490f, 0f, 510f } })
                p.Shape(Dark, Mirrored(x, part));
            foreach (float side in new[] { -1f, 1f })
                if (rotor)
                    p.Shape(Dark, x + side * 35f, 252f, x + side * 78f, 262f, x + side * 78f, 284f, x + side * 35f, 290f);
                else
                {
                    p.Shape(Dark, x + side * 30f, 268f, x + side * 214f, 376f, x + side * 214f, 402f, x + side * 30f, 360f);
                    p.Shape(Dark, x + side * 26f, 462f, x + side * 92f, 512f, x + side * 92f, 530f, x, 510f);
                }
            all.AddRange(new[] { all[0], all[1] });
            p.Path(2f, Look.Line, all.ToArray());
            if (!rotor)
                return;
            p.Ring(x, 262f, 196f, 1.6f, Look.Pane, 48);
            p.Line(x - 138f, 124f, x + 138f, 400f, 5f, Look.Pane);
            p.Line(x + 138f, 124f, x - 138f, 400f, 5f, Look.Pane);
        }

        /// <summary>What's under the pointer. While a job is held, only seats count.</summary>
        public static Spot Under(List<Spot> spots, float x, float y, bool held)
        {
            for (int i = spots.Count - 1; i >= 0; i--)
                if ((!held || spots[i].What == On.Seat) && spots[i].Has(x, y))
                    return spots[i];
            return default;
        }
    }
}
