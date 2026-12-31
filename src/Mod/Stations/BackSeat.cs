using System.Collections.Generic;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// A look at the crew seats without a second player: a key takes the pilot's view to each of them in turn, and back. Only with the solo
    /// test on, in a single-player mission, in an aircraft of the player's own that has such a seat. It puts the view point over that
    /// seat in every frame, and nothing else: the player still flies, and still has the pilot's seat. What the view point hangs on
    /// stays the same, because the game's cameras hang on it in turn. Up to 0.6.1 it was hung on the rear cockpit. Both missions
    /// that were left that way ended with errors of the game's own HUD, which had lost its camera, and none of the five that were
    /// left from the front seat did.
    /// </summary>
    internal static class BackSeat
    {
        private static Aircraft? _aircraft;
        private static SeatPlan? _plan;
        private static Transform? _view, _back;
        private static Vector3 _place, _eye;
        private static Quaternion _turn, _looks;

        /// <summary>The aircraft whose back seat the pilot looks out of now, or null.</summary>
        public static Aircraft? Now => _aircraft;

        /// <summary>That seat.</summary>
        public static SeatPlan? Plan => _aircraft is null ? null : _plan;

        public static void Tick()
        {
            Aircraft? own = Station.Alone(CrewMod.Crew);
            List<SeatPlan> plans = own == null || own.disabled || own.definition == null || own.cockpitViewPoint == null || own.pilots == null || own.pilots.Length == 0 || own.pilots[0] == null ? new List<SeatPlan>() : Plans(own);
            int here = _aircraft is null ? -1 : plans.FindIndex(plan => plan.Seat == _plan!.Seat);
            if (!(_aircraft is null) && (here < 0 || !ReferenceEquals(own, _aircraft)))
                Leave("the solo test is over");
            Hold();
            if (plans.Count == 0 || !Keys.Down(Control.BackSeat) || !Keys.Free || !Screens.InCockpitView(own!))
                return;
            int next = _aircraft is null ? 0 : here + 1;
            if (!(_aircraft is null))
                Leave(next < plans.Count ? "on to the next seat" : "back in front");
            if (next < plans.Count)
                Sit(own!, plans[next]);
        }

        /// <summary>The seats with screens of ours that this aircraft has: the specialist's first, and then the others by their number.</summary>
        private static List<SeatPlan> Plans(Aircraft own)
        {
            string vehicle = own.definition.jsonKey;
            var plans = new List<SeatPlan>();
            if (Seats.Find(vehicle) is SeatPlan rear)
                plans.Add(rear);
            for (int seat = 1; seat < own.pilots.Length; seat++)
                if (own.pilots[seat] != null && Station.For(vehicle, seat) is Stand stand)
                    plans.Add(stand.Look);
            return plans.FindAll(plan => own.pilots.Length > plan.Seat && own.pilots[plan.Seat] != null);
        }

        private static void Sit(Aircraft aircraft, SeatPlan plan)
        {
            Transform view = aircraft.cockpitViewPoint, front = aircraft.pilots[0].transform, back = aircraft.pilots[plan.Seat].transform;
            _aircraft = aircraft;
            _plan = plan;
            _view = view;
            _back = back.parent;
            _place = view.localPosition;
            _turn = view.localRotation;
            // The same eye above another seat, measured from the cockpit part around that one. The pilot's body nods, and that isn't followed.
            _eye = _back.InverseTransformPoint(back.TransformPoint(front.InverseTransformPoint(view.position)));
            _looks = Quaternion.Inverse(_back.rotation) * back.rotation * Quaternion.Inverse(front.rotation) * view.rotation;
            Hold();
            Plugin.Log.LogInfo($"SOLO LOOK: the pilot's view is in the {plan.Name}'s {plan.Place} now. The pilot still flies.");
        }

        /// <summary>The view is over that seat for this frame.</summary>
        private static void Hold()
        {
            if (!(_aircraft is null) && _view != null && _back != null)
                _view.SetPositionAndRotation(_back.TransformPoint(_eye), _back.rotation * _looks);
        }

        public static void Leave(string why)
        {
            if (_aircraft is null)
                return;
            _aircraft = null;
            if (_view != null)
            {
                _view.localPosition = _place;
                _view.localRotation = _turn;
            }
            _view = _back = null;
            Plugin.Log.LogInfo($"Solo look at the {_plan?.Place} ended: {why}.");
        }
    }
}
