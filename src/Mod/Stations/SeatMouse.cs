using NuclearOption.Networking;

namespace CrewStations
{
    /// <summary>
    /// The mouse pointer for every crew seat that has no screens of this plugin's own: the pointing key brings it out, and the
    /// next press gives it back. The seats with screens look after it themselves. Whoever flies the aircraft never has it.
    /// There's nothing of this plugin's to click in such a seat yet, so all it does is hold the view and the aim still.
    /// </summary>
    internal static class SeatMouse
    {
        private static readonly Loan _loan = new Loan();
        private static Aircraft? _aircraft;
        private static bool _out, _atGun, _told;

        /// <summary>Every frame, after the seats with screens. It only asks the crew system anything when the key goes down or the pointer is out.</summary>
        public static void Tick()
        {
            Aircraft? aircraft = CrewMod.Boarded;
            if (!ReferenceEquals(aircraft, _aircraft))
            {
                End();
                _aircraft = aircraft;
                _told = false;
            }
            bool pressed = Keys.Down(Control.Point);
            if (aircraft == null || (!pressed && !_out))
                return;
            bool atGun = CrewMod.AtGun;
            // Through a gun's camera the mouse is what aims, so going there gives it back.
            if (_out && atGun != _atGun)
                End();
            _atGun = atGun;
            if (_loan.Wanted(pressed, Free(aircraft, atGun)))
            {
                Pointer.Take();
                if (!_out)
                    Say(atGun);
                _out = true;
            }
            else
                End();
        }

        private static bool Free(Aircraft aircraft, bool atGun) =>
            CrewMod.Crew is object crew && !aircraft.disabled && GameManager.GetLocalPlayer(out Player me) && me != null
            && SeatRules.MayPoint(Station.Here || Specialist.Here, CrewMod.SeatOf(crew, me.NetId), CrewMod.Flies(crew, me.NetId), CrewMod.InOwnSeat || atGun) && Keys.Free;

        /// <summary>What the arrow is for and how to be rid of it, once for each time aboard.</summary>
        private static void Say(bool atGun)
        {
            Plugin.Log.LogInfo($"Mouse pointer out in a seat without our screens, {(atGun ? "at a gun's camera" : "in the seat view")}.");
            if (_told)
                return;
            _told = true;
            CrewMod.Show($"Mouse pointer on. {Keys.Label(Control.Point)} again to look and aim.");
        }

        public static void End()
        {
            _loan.End();
            if (_out)
                Pointer.GiveBack();
            _out = false;
        }
    }
}
