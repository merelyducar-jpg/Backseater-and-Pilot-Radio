using System;

namespace CrewStations
{
    /// <summary>
    /// A crew seat with the pages, the six keys and the pointer of the Alkyon's display: on a monitor of ours where the seat has no
    /// screen of its own, and otherwise on the aircraft's own glass, with the keys along its lower edge. Everything that was measured or decided for one such seat is in here, so that a further one needs only another of
    /// these. Places are in metres in the cockpit part that it stands in. No game types, so the checks can try all of it.
    /// </summary>
    internal sealed class Stand
    {
        /// <summary>The game's own name for the aircraft, and the players'.</summary>
        public string Vehicle = "", Name = "";

        /// <summary>For the top of each page. The art team's frames have the Alkyon and its seat there, as part of the picture.</summary>
        public string Title = "";

        /// <summary>The seat's number, and where that is in words.</summary>
        public int Seat;
        public string Place = "";

        /// <summary>The cockpit part that it stands in, and how many points its shape has. Another count means the game has changed it.</summary>
        public string Inside = "", Mesh = "";
        public int Points;

        /// <summary>CAM opens the gun page. Without this it has the target picture, as in the Alkyon.</summary>
        public bool Gun;

        /// <summary>
        /// All of the aircraft's own glass at this seat, or null for a monitor of ours. The game's own picture stays what it
        /// starts with and goes back to. A page covers it, and what the page leaves free of it is dark.
        /// </summary>
        public Face? Own;

        /// <summary>
        /// Somebody in another seat can read it. Lines from every other seat's eye to the glass in the installed models say that
        /// a pilot sees all of the glass beside them, and that nobody else sees the front of a monitor of ours: an ejection
        /// seat or a panel is in between, or they're behind it. So the others get its case and not what's on it.
        /// </summary>
        public bool Shared => Own != null && !Alone;

        /// <summary>The aircraft's own glass at this seat faces nobody but whoever sits there.</summary>
        public bool Alone;

        /// <summary>What it opens with as long as the player hasn't picked another page in the settings. The game's own picture is one press away either way.</summary>
        public CrewStations.Page Opens = CrewStations.Page.Stock;

        /// <summary>The art team's unit in the plugin, without the lettering on its keys. Nothing on a glass of the aircraft's own.</summary>
        public string Body = "";

        /// <summary>Where the eye rests.</summary>
        public Spot Eye;

        /// <summary>How far the head may go from there, where the game's own limits would take it into a monitor. Null without that.</summary>
        public Room? Room;

        /// <summary>The page on the glass. It's a little lower than the glass, which stays dark above and below it.</summary>
        public Face Page = null!;

        /// <summary>The page of a second monitor below, with the list of targets, and the art team's unit for it. Null without one.</summary>
        public Face? Lower;
        public string LowerBody = "";

        /// <summary>
        /// All of a second glass that the aircraft has at this seat itself. The list is on that one then, without a monitor of ours, and
        /// what it leaves free of the glass is dark. Null in every other seat.
        /// </summary>
        public Face? LowerOwn;

        /// <summary>
        /// Only on the wide panel, which has three screens in one unit: the map's, which is always on it, and a strip of figures under
        /// the list. The list is Lower then, straight ahead, and Page is the one for everything else. Null in every other seat.
        /// </summary>
        public Face? Chart, Strip;

        /// <summary>
        /// The cockpit's own shape, which the second monitor stands in and gets its plain finish from, when Inside is only the glass.
        /// Its name, its shape's and how many points that has. It lies in the same frame as the glass.
        /// </summary>
        public string Shell = "", ShellMesh = "";
        public int ShellPoints;

        /// <summary>How far the two units are moved from where they were drawn. One unit then serves several aircraft.</summary>
        public Spot BodyAt { get; set; }

        /// <summary>The faces of the six keys from left to right, and the lettering on them.</summary>
        public Face[] Keys = Array.Empty<Face>(), Letters = Array.Empty<Face>();

        /// <summary>How far in front of the glass and of the keys our own surfaces are. The team's lettering lies 0.02 mm above a key, which would flicker.</summary>
        public const float PageLift = 0.0015f, LetterLift = 0.0008f, DarkLift = 0.0007f;

        /// <summary>For the solo look at this seat.</summary>
        public SeatPlan Look => new SeatPlan { Vehicle = Vehicle, Name = Name, Seat = Seat, Place = Place };

        /// <summary>What a line from the eye meets first. From behind it meets nothing.</summary>
        public Hit Meet(Spot from, Spot along)
        {
            for (int i = 0; i < Keys.Length; i++)
                if (Keys[i].Meet(from, along, 0f, out _, out _, out _))
                    return new Hit(Touch.Key, i, 0f, 0f);
            return Page.Meet(from, along, PageLift, out float x, out float y, out _) ? new Hit(Touch.Glass, -1, x, y) : default;
        }

        /// <summary>The same for the second monitor. It has no keys, only its glass.</summary>
        public Hit MeetLower(Spot from, Spot along) =>
            Lower != null && Lower.Meet(from, along, PageLift, out float x, out float y, out _) ? new Hit(Touch.Below, -1, x, y) : default;

        /// <summary>And for the wide panel's map.</summary>
        public Hit MeetChart(Spot from, Spot along) =>
            Chart != null && Chart.Meet(from, along, PageLift, out float x, out float y, out _) ? new Hit(Touch.Chart, -1, x, y) : default;

        // Four seats have nothing in front of them but the cabin or a sight. They have the twin panel: the pages on the left glass, the list of
        // targets on the right one, side by side straight ahead, so both are in view without turning the head. Up to 0.18.1 the list hung
        // under the other one there, 45 degrees down, where nobody saw it without looking for it. tools/mounts/twin_panel.py builds it, and
        // each was tried against the installed model (0.35.4): it touches only what it's fixed to, and hides no screen of the game's.

        /// <summary>
        /// The Chicane's gunner, with nothing but the sight ahead. Two struts from the face of the gunner's console, 55 cm from the eye. The
        /// hands have 15 cm. The four screens behind belong to the pilot and stay as they are.
        /// </summary>
        public static readonly Stand Chicane = Twin(new Stand
        {
            Vehicle = "AttackHelo1", Name = "Chicane", Title = "SAH-46 / GUNNER", Seat = 1, Place = "gunner's seat", Gun = true, Room = new Room { Ahead = 0.24f },
            Inside = "cockpit_F", Mesh = "attackhelo1_cockpit_F", Points = 3853, Body = "TP1-CH46.arm", Eye = (0f, 0.9437f, -0.3648f),
        }, 0.94f);

        /// <summary>
        /// In the back of the Compass: the wide panel, on two struts to each side wall. Two monitors one above the other were
        /// too small and too low here, with the list by the hands.
        /// </summary>
        public static readonly Stand Compass = Around(new Stand
        {
            Vehicle = "trainer", Name = "Compass", Title = "T/A-30 / WSO", Seat = 1, Place = "back seat",
            Inside = "cockpit_R", Mesh = "trainer_cockpit_R", Points = 3690, Body = "WP1-TA30.arm", Eye = (0f, 0.7319f, 0.1651f),
        });

        /// <summary>In the back of the Vagrant: the same panel. Only its feet differ, because the walls lean here. Its upper corners just clear the frame of the canopy.</summary>
        public static readonly Stand Vagrant = Around(new Stand
        {
            Vehicle = "VTOLTrainer1", Name = "Vagrant", Title = "VT-7 / WSO", Seat = 1, Place = "back seat",
            Inside = "cockpit_R", Mesh = "VTOLTrainer1_cockpit_R", Points = 4622, Body = "WP1-VT7.arm", Eye = (0f, 0.5769f, -0.0421f),
        });

        /// <summary>The Tarantula's WSO, on a mast from the floor behind the feet, which have 14 cm to it.</summary>
        public static readonly Stand Tarantula = Twin(new Stand
        {
            Vehicle = "QuadVTOL1", Name = "Tarantula", Title = "VL-49 / WSO", Seat = 2, Place = "WSO's seat", Gun = true, Room = new Room { Ahead = 0.27f },
            Inside = "cockpit_internal", Mesh = "quadVTOL1_cockpit_int", Points = 29795, Body = "TP1-VL49.arm", Eye = (-0.670f, 0.6517f, -0.8859f),
        }, 1f);

        /// <summary>The Mercator's loadmaster sits behind the pilots with only the cabin ahead. Two struts from the left wall. The hands have 9 cm.</summary>
        public static readonly Stand MercatorRear = Twin(new Stand
        {
            Vehicle = "CargoJet1", Name = "Mercator", Title = "C-75 / LOAD", Seat = 2, Place = "loadmaster's seat", Room = new Room { Ahead = 0.27f },
            Inside = "cockpit_int", Mesh = "CargoJet1_cockpit_int", Points = 16304, Body = "TP1-C75R.arm", Eye = (-1.094f, 0.2514f, -0.9638f),
        }, 1f);

        /// <summary>
        /// In the back of the Cricket the pilot's seat is only 80 cm from the eye. So the panel is smaller here and 40 cm away, which looks the
        /// same as elsewhere, on a strut to each side wall. The hands have 63 mm.
        /// </summary>
        public static readonly Stand Cricket = Twin(new Stand
        {
            Vehicle = "COIN", Name = "Cricket", Title = "CI-22 / WSO", Seat = 1, Place = "back seat", Room = new Room { Ahead = 0.12f },
            Inside = "cockpit_R", Mesh = "COIN_cockpit_R_LOD0", Points = 1370, Body = "TP1-CI22.arm", Eye = (0f, 0.6367f, 0.0209f),
        }, 0.684f);

        // The seats beside the pilot have a screen of the aircraft's own in front. Its places are half a millimetre in front of that glass. The
        // list stands beside it at almost the same height, with at least 80 percent of it in view straight ahead. Up to 0.18.1 it was 29 to
        // 46 degrees down. Each place is inside the windows, covers no large screen of either player's, and is clear of every lever's whole way.

        /// <summary>
        /// The tightest of them: screens from side to side, and to the right the windscreen is only 50 cm away. So the list is at 71 percent of
        /// the usual size to the left of the WSO, above the middle of the panel, on an arm from its top. The head has to stay clear of it.
        /// </summary>
        public static readonly Stand Medusa = Beside(OnGlass(new Stand
        {
            Vehicle = "EW1", Name = "Medusa", Title = "EW-25 / WSO", Seat = 1, Place = "WSO's seat", Room = new Room { Ahead = 0.20f },
            Inside = "targetScreen", Mesh = "EW1_targetScreen", Points = 72, Eye = (0.433f, 0.5236f, -0.2913f),
            Shell = "cockpit_F_int", ShellMesh = "EW1_cockpit_int", ShellPoints = 15615,
        }, (0.34745f, 0.181291f, 0.41335f), (0.63675f, 0.181291f, 0.41335f), (0.34745f, 0.342901f, 0.493963f)),
            "TGT-S1-EW25.arm", (0.400f, -0.123f, -0.092f), 6.83f, (-0.1596f, 0.5891f, 0.3558f), -22f, 8.5f, 0.7086f);

        /// <summary>To the right of the WSO on an arm from the instrument panel. The arms have 30 cm to it.</summary>
        public static readonly Stand Darkreach = Beside(OnGlass(new Stand
        {
            Vehicle = "Darkreach", Name = "Darkreach", Title = "SFB-81 / WSO", Seat = 1, Place = "WSO's seat", Room = new Room { Ahead = 0.32f },
            Inside = "tacScreen", Mesh = "sfb_tacscreen", Points = 72, Eye = (0.494f, 1.3545f, 0.7842f),
            Shell = "cockpit_int", ShellMesh = "sfb_cockpit_int", ShellPoints = 23405,
        }, (0.24272f, 0.962861f, 1.626672f), (0.57782f, 0.962857f, 1.626388f), (0.242779f, 1.161657f, 1.692463f)),
            "TGT-S1-SFB81.arm", (0.494f, 0.623f, 0.953f), 0f, (0.3201f, 0.5921f, 0.3435f), 32f, 13f, 0.8245f);

        /// <summary>To the right of the copilot on an arm from the top of the instrument panel, over the panel's edge.</summary>
        public static readonly Stand Ibis = Beside(OnGlass(new Stand
        {
            Vehicle = "UtilityHelo1", Name = "Ibis", Title = "UH-90 / COPILOT", Seat = 1, Place = "copilot's seat", Room = new Room { Ahead = 0.32f },
            Inside = "tacscreen", Mesh = "utilityHelo1_tacscreen", Points = 32, Eye = (0.490f, 0.6717f, -0.2076f),
            Shell = "cockpit_int", ShellMesh = "utilityHelo1_cockpit_int", ShellPoints = 23428,
        }, (0.17755f, 0.270832f, 0.695004f), (0.45365f, 0.270832f, 0.695004f), (0.17755f, 0.466472f, 0.715402f)),
            "TGT-S1-UH90.arm", (0.490f, -0.017f, -0.142f), 0f, (0.2104f, 0.5126f, 0.5121f), 20f, 16f, 0.872f);

        /// <summary>To the right of the copilot on an arm from the sill of the nose window. The stick has 13 cm to it on its whole way.</summary>
        public static readonly Stand TarantulaFront = Beside(OnGlass(new Stand
        {
            Vehicle = "QuadVTOL1", Name = "Tarantula", Title = "VL-49 / COPILOT", Seat = 1, Place = "copilot's seat", Room = new Room { Ahead = 0.32f },
            Inside = "tacScreen", Mesh = "quadVTOL1_tacscreen", Points = 34, Eye = (0.670f, 0.6517f, 0.5911f),
            Shell = "cockpit_internal", ShellMesh = "quadVTOL1_cockpit_int", ShellPoints = 29795,
        }, (0.22f, 0.247943f, 1.491524f), (0.5146f, 0.247943f, 1.491524f), (0.22f, 0.437841f, 1.527093f)),
            "TGT-S1-VL49C.arm", (0.670f, -0.077f, 0.656f), 0f, (0.2104f, 0.5526f, 0.5131f), 20f, 16f, 0.872f);

        /// <summary>To the right of the copilot, 82 cm from the eye, on an arm from the instrument panel.</summary>
        public static readonly Stand Mercator = Beside(OnGlass(new Stand
        {
            Vehicle = "CargoJet1", Name = "Mercator", Title = "C-75 / COPILOT", Seat = 1, Place = "copilot's seat",
            Inside = "tacScreen", Mesh = "cargoJet1_tacscreen", Points = 64, Eye = (0.500f, 0.2514f, 0.3752f),
            Shell = "cockpit_int", ShellMesh = "CargoJet1_cockpit_int", ShellPoints = 16304,
        }, (0.36379f, -0.129981f, 1.232438f), (0.66224f, -0.129981f, 1.232438f), (0.36379f, 0.07261f, 1.296262f)),
            "TGT-S1-C75.arm", (0.450f, -0.480f, 0.534998f), 0f, (0.4697f, 0.5191f, 0.5119f), 32f, 15f, 1.0904f);

        /// <summary>
        /// The back seat of the FS-41 Eclipse, a plane by Aryx that isn't part of the game, as version 1.2.5 has it. It has two large screens
        /// one above the other, 71 and 77 cm from the eye, so nothing of ours is put in: the pages are on the upper one, as the owner picked
        /// it, and the list on the lower one. The two small ones beside them stay the plane's own. Its canopy is closer than the game's own
        /// limits for the head, which would take it through the glass, so here it goes less far.
        /// </summary>
        public static readonly Stand Eclipse = Below(OnGlass(new Stand
        {
            Vehicle = "Aryx_Interceptor1", Name = "Eclipse", Title = "FS-41 / WSO", Seat = 1, Place = "back seat", Alone = true, Opens = CrewStations.Page.Map,
            Room = new Room { Left = 0.18f, Right = 0.18f, Up = 0.08f, Ahead = 0.30f },
            Inside = "TacScreen", Mesh = "Aryx_Interceptor1_TacScreen", Points = 354, Eye = (0f, 0.8879f, -0.5739f),
        }, (-0.163936f, 0.596569f, 0.072876f), (0.164984f, 0.596575f, 0.072878f), (-0.163936f, 0.805029f, 0.152561f)),
            (-0.174219f, 0.332207f, 0.014979f), (0.173348f, 0.332207f, 0.014979f), (-0.174219f, 0.552507f, 0.099191f));

        /// <summary>
        /// Only the second monitor for the Alkyon's WSO, whose first display is Shape. It stands on the console to the right of the seat
        /// and faces the eye, 62 cm away, at almost the height of the first display, because further down nobody could look at both. The
        /// hand on the stick has 12 cm to it, it covers no screen, and it keeps 7 mm to the door's glass. The cockpit's frame leans back 7.5 degrees against the seat's.
        /// </summary>
        public static readonly Stand Alkyon = Beside(new Stand
        {
            Vehicle = Shape.Vehicle, Name = "Alkyon", Seat = Shape.Seat, Place = "WSO's seat", Eye = (0.42f, 0.26198f, -0.35437f),
            Shell = "cockpit_int", ShellMesh = "fastBomber1_cockpit_int", ShellPoints = 24405,
        }, "TGT-S1-AB4.arm", (0.42f, -0.42f, -0.108f), 7.5f, (0.343f, 0.466f, 0.301f), 37f, 23f);

        /// <summary>All seats but the Alkyon's, whose display is older than this.</summary>
        public static readonly Stand[] All = { Chicane, Compass, Vagrant, Tarantula, Medusa, Darkreach, Ibis, TarantulaFront, Mercator, MercatorRear, Cricket, Eclipse };

        /// <param name="seat">The number of the seat, or less than nothing for the first one that this aircraft has.</param>
        public static Stand? Of(string vehicle, int seat = -1) => Array.Find(All, stand => stand.Vehicle == vehicle && (seat < 0 || stand.Seat == seat));

        /// <summary>
        /// The page and the keys on a glass that's there already, in the middle of it and as large as fits. The keys are along the
        /// lower edge, because there are none on the panel that would be free.
        /// </summary>
        private static Stand OnGlass(Stand stand, Spot lowerLeft, Spot lowerRight, Spot upperLeft)
        {
            const float row = 42f, tall = 36f, step = 108f, across = 100f, letters = 77.5f;
            stand.Own = new Face(Pages.Width, Pages.Height, lowerLeft, lowerRight, upperLeft);
            Spot right = (lowerRight - lowerLeft) * (1f / stand.Own.Wide), up = (upperLeft - lowerLeft) * (1f / stand.Own.High);
            float one = Math.Min(stand.Own.Wide / Pages.Width, stand.Own.High / (Pages.Height + row));
            Spot low = (lowerRight + upperLeft) * 0.5f - right * (one * Pages.Width / 2f) - up * (one * (Pages.Height + row) / 2f);
            Face Part(int width, int height, float x, float y, float wide, float high)
            {
                Spot left = low + right * (one * x) + up * (one * y);
                return new Face(width, height, left, left + right * (one * wide), left + up * (one * high));
            }
            stand.Page = Part(Pages.Width, Pages.Height, 0f, row, Pages.Width, Pages.Height);
            stand.Keys = new Face[KeyCaps.Count];
            stand.Letters = new Face[KeyCaps.Count];
            for (int i = 0; i < KeyCaps.Count; i++)
            {
                stand.Keys[i] = Part(KeyCaps.Width, KeyCaps.Height, i * step, (row - tall) / 2f, across, tall);
                stand.Letters[i] = Part(KeyCaps.Width, KeyCaps.Height, i * step + (across - letters) / 2f, (row - tall) / 2f, letters, tall);
            }
            return stand;
        }

        /// <summary>The list on a second glass that's there already, in the middle of it and as large as fits.</summary>
        private static Stand Below(Stand stand, Spot lowerLeft, Spot lowerRight, Spot upperLeft)
        {
            Face all = stand.LowerOwn = new Face(Pages.Width, Pages.Height, lowerLeft, lowerRight, upperLeft);
            Spot right = (lowerRight - lowerLeft) * (1f / all.Wide), up = (upperLeft - lowerLeft) * (1f / all.High);
            float one = Math.Min(all.Wide / Pages.Width, all.High / Pages.Height), wide = one * Pages.Width, high = one * Pages.Height;
            Spot low = (lowerRight + upperLeft) * 0.5f - right * (wide / 2f) - up * (high / 2f);
            stand.Lower = new Face(Pages.Width, Pages.Height, low, low + right * wide, low + up * high);
            return stand;
        }

        /// <summary>
        /// A second monitor on a post of its own, anywhere beside the seat. tools/mounts/side_mount.py builds the unit, with the same
        /// numbers in the seat's own frame: right, up and ahead.
        /// </summary>
        /// <param name="seat">Where that frame begins in the cockpit part.</param>
        /// <param name="nod">How far the cockpit part leans back against it, in degrees.</param>
        /// <param name="middle">Of the glass.</param>
        /// <param name="yaw">How far it's turned, as somebody looks at it straight on: to the right of straight ahead.</param>
        /// <param name="size">Of the housing and the glass, 1 for what the art team drew.</param>
        private static Stand Beside(Stand stand, string body, Spot seat, float nod, Spot middle, float yaw, float lean, float size = 1f)
        {
            const double degree = Math.PI / 180.0;
            float cy = (float)Math.Cos(yaw * degree), sy = (float)Math.Sin(yaw * degree), cl = (float)Math.Cos(lean * degree), sl = (float)Math.Sin(lean * degree);
            float cn = (float)Math.Cos(nod * degree), sn = (float)Math.Sin(nod * degree);
            Spot In(Spot v) => new Spot(v.X, cn * v.Y + sn * v.Z, cn * v.Z - sn * v.Y);
            Spot right = In((cy, 0f, -sy)) * (Glass * size), up = In((sy * sl, cl, cy * sl)) * (Glass * size * Pages.Height / Pages.Width), left = seat + In(middle) - right * 0.5f - up * 0.5f;
            stand.Lower = new Face(Pages.Width, Pages.Height, left, left + right, left + up);
            stand.LowerBody = body;
            return stand;
        }

        /// <summary>How wide the glass of the art team's TGT r1 is.</summary>
        private const float Glass = 0.272f;

        /// <summary>
        /// The twin panel: two glasses of the same size at the same height straight ahead, 17 degrees below the horizon, under one hood. All
        /// six keys are under the left one. tools/mounts/twin_panel.py builds the unit with the same numbers.
        /// </summary>
        /// <param name="size">1 is 585 mm from the eye. Smaller is nearer by as much, so it always looks the same.</param>
        private static Stand Twin(Stand stand, float size)
        {
            float far = 0.585f * size, wide = 0.264f * size, tall = wide * Pages.Height / Pages.Width, row = -(tall / 2f + 0.024f * size);
            Board At(float yaw)
            {
                var board = new Board(default, yaw, 17f);
                return new Board(stand.Eye - board.Towards * far, yaw, 17f);
            }
            Board left = At(-14.6f), right = At(14.6f);
            stand.Page = left.Plane(Pages.Width, Pages.Height, 0f, 0f, wide, tall, 0f);
            stand.Lower = right.Plane(Pages.Width, Pages.Height, 0f, 0f, wide, tall, 0f);
            Face Key(int key, float across, float high) => left.Plane(KeyCaps.Width, KeyCaps.Height, (key - 2.5f) * 0.041f * size, row, across * size, high * size, 0.007f * size);
            stand.Keys = new Face[KeyCaps.Count];
            stand.Letters = new Face[KeyCaps.Count];
            for (int key = 0; key < KeyCaps.Count; key++)
                (stand.Keys[key], stand.Letters[key]) = (Key(key, 0.035f, 0.015f), Key(key, 0.0272f, 0.013f));
            return stand;
        }

        /// <summary>
        /// The wide panel for a back seat: three glasses of the same size around the eye, all 51 cm from it, under one hood. The list is
        /// straight ahead, 17 degrees below the horizon, so it can be read with the head up. The map is to the left of it with three
        /// of the keys, and everything else to the right with the others. tools/mounts/wide_panel.py builds the unit with the same numbers.
        /// </summary>
        private static Stand Around(Stand stand)
        {
            const float far = 0.485f, wide = 0.290f, tall = wide * Pages.Height / Pages.Width, row = -(tall / 2f + 0.012f + 0.0135f), apart = 0.062f;
            Board At(float yaw, float down)
            {
                var board = new Board(default, yaw, down);
                return new Board(stand.Eye - board.Towards * far, yaw, down);
            }
            // High enough that the left forearm on its way to the throttle stays below the keys.
            Board left = At(-38f, 14f), ahead = At(0f, 14f), right = At(38f, 14f);
            Face Glass(Board board) => board.Plane(Pages.Width, Pages.Height, 0f, 0f, wide, tall, 0f);
            (stand.Chart, stand.Lower, stand.Page) = (Glass(left), Glass(ahead), Glass(right));
            stand.Strip = ahead.Plane(StripPage.Width, StripPage.Height, 0f, row, wide, wide * StripPage.Height / StripPage.Width, 0.0036f);
            // From the six keys' own order: MAP, and to the right of it the two for its scale. The other three are under the right glass.
            (Board Board, float X)[] keys = { (left, -apart), (right, -apart), (right, 0f), (right, apart), (left, 0f), (left, apart) };
            stand.Keys = Array.ConvertAll(keys, key => key.Board.Plane(KeyCaps.Width, KeyCaps.Height, key.X, row, 0.046f, 0.016f, 0.007f));
            stand.Letters = Array.ConvertAll(keys, key => key.Board.Plane(KeyCaps.Width, KeyCaps.Height, key.X, row, 0.0293f, 0.014f, 0.007f));
            // The game's own limits would let it to 13 mm from the list.
            stand.Room = new Room { Ahead = 0.18f };
            return stand;
        }

        /// <summary>A flat unit that leans back and is turned to one side, seen straight on.</summary>
        private readonly struct Board
        {
            private readonly Spot _middle, _right, _up;
            public readonly Spot Towards;

            /// <param name="yaw">To the right of straight ahead, and the lean backwards, in degrees.</param>
            public Board(Spot middle, float yaw, float lean)
            {
                double angle = lean * Math.PI / 180.0, turn = yaw * Math.PI / 180.0;
                float cl = (float)Math.Cos(angle), sl = (float)Math.Sin(angle), cy = (float)Math.Cos(turn), sy = (float)Math.Sin(turn);
                (_middle, _right, _up, Towards) = (middle, (cy, 0f, -sy), (sy * sl, cl, cy * sl), (-sy * cl, sl, -cy * cl));
            }

            /// <param name="x">Its middle on the board, and how large it is there. Before: how far it stands out.</param>
            public Face Plane(int width, int height, float x, float y, float across, float tall, float before)
            {
                Spot low = _middle + _up * (y - tall / 2f) + Towards * before, left = low + _right * (x - across / 2f);
                return new Face(width, height, left, low + _right * (x + across / 2f), left + _up * tall);
            }
        }
    }
}
