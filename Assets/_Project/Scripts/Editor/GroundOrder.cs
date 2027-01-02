namespace IdleGrounds.Editor
{
    /// <summary>
    /// Sorting orders of an Island's ground tilemaps on the "Ground" layer, bottom to top. Two maps that can cover the same spot
    /// never share a number: Unity may draw tied tilemaps in either order, and did so per tile chunk, which cut patches off along
    /// the play square (IslandGroundTests). Below: the curved coast's walls and side faces (-3, -4); above: zone tints (10-12),
    /// coast-margin decor (13), placement guide (14).
    /// </summary>
    public static class GroundOrder
    {
        public const int Coast = -2, Ground = -1, Value = 0, Macro = 1, Overlay = 2, FieldBase = 3, PatchA = 4, PatchB = 5;
        /// <summary>Water (Fishing, Lotus Marsh) and the stone path (Center) are never on one Island.</summary>
        public const int Water = 6, Path = 6;
        public const int IceHoles = 7, Scatter = 7, Flowers = 8;
        /// <summary>Glow lies on interior cells only, the lip on the coast edge: they never meet.</summary>
        public const int Glow = 9, CoastLip = 9;
        public const int MarginDecor = 13;
    }
}
