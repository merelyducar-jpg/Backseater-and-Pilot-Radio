namespace RadarsLayer
{
    /// <summary>What map the player is looking at, and through whose eyes.</summary>
    internal readonly struct GameView
    {
        public readonly DynamicMap? Map;
        public readonly FactionHQ? Side;
        public readonly Aircraft? Sortie;
        public readonly View View;

        private GameView(DynamicMap? map, FactionHQ? side, Aircraft? sortie, View view)
        {
            Map = map;
            Side = side;
            Sortie = sortie;
            View = view;
        }

        /// <summary>Destroyed objects come back as real nulls, so callers can compare references.</summary>
        public static GameView Read()
        {
            DynamicMap? map = Alive(SceneSingleton<DynamicMap>.i);
            FactionHQ? side = map is null ? null : Alive(map.HQ);
            FactionHQ? own = GameManager.GetLocalHQ(out FactionHQ local) ? Alive(local) : null;
            Aircraft? flying = GameManager.GetLocalAircraft(out Aircraft aircraft) ? Alive(aircraft) : null;
            CombatHUD? hud = Alive(SceneSingleton<CombatHUD>.i);
            Aircraft? onHud = hud is null ? null : Alive(hud.aircraft);

            bool inMission = map is object
                             && (GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer);
            bool someoneElses = onHud is object && !ReferenceEquals(onHud, flying);
            View view = Rules.ViewFor(inMission, side is object, side is object && ReferenceEquals(side, own), someoneElses);
            return new GameView(map, side, flying ?? onHud, view);
        }

        private static T? Alive<T>(T? thing) where T : UnityEngine.Object => thing == null ? null : thing;
    }
}
