using UnityEngine;

namespace Captives;

// What can be built for them. (Saved and sent as numbers: only add at the end.)
public enum Site { Altar, Tent, Hut, Trough, Infirmary, Stake, Tower, Temple, Storehouse, Workshop, Kitchen, Grave }

// One building: what it takes, what it looks like, what is solid about it, and the places in it that matter.
public sealed class Design
{
    static Vector3 V(float x, float y, float z) => new(x, y, z);

    public Site Kind;
    public string Title;
    // In the order they are asked for. Bit: which pieces of the finished building that item stands for.
    public (int Item, int Count, Bit Bit)[] Needs;
    public Piece[] Pieces;
    // The same building seen from further away.
    public Piece[] Far = Array.Empty<Piece>(), Farther = Array.Empty<Piece>();
    // Its box, as a blueprint.
    public Vector3 Mid, Size;
    public (bool Bodies, Vector3 At, Vector3 Turn, Vector3 Size)[] Solid = Array.Empty<(bool, Vector3, Vector3, Vector3)>();
    // The ground nobody can path through.
    public (Vector3 At, float X, float Z, float High)[] Cuts = Array.Empty<(Vector3, float, float, float)>();
    // Where they lie down (feet first), and where they stand or kneel at it, looking at its middle.
    public (Vector3 At, float Yaw)[] Beds = Array.Empty<(Vector3, float)>();
    public Vector3[] Round = Array.Empty<Vector3>();
    // Wide things follow the slope of the ground, tall ones stand straight.
    public bool Leans;
    public float Hp = 300, Reach = 1.5f;

    // Live: the materials its pieces use, and one mesh for each thing you add.
    public readonly List<Material> Mats = new();
    public Mesh[] Parts;
    public int Units => Needs.Sum(x => x.Count);
    // Two apart: the SDK gives a recipe's finished structure the Bolt prefab id N and its blueprint N - 1.
    public int Recipe => 7420802 + (int)Kind * 2;
    public string Prefab => "CaptivesSite" + (int)Kind;

    public const int Stick = 392, Rock = 393, Log = 78, Cloth = 415, Rope = 403, Bone = 405, Skull = 430, Hide = 472;

    static Vector3[] Ring(float r, int n, float from = 0)
    {
        var l = new Vector3[n];
        for (var i = 0; i < n; i++)
        {
            var a = (from + i * 360f / n) * MathF.PI / 180;
            l[i] = new Vector3(MathF.Sin(a) * r, 0, MathF.Cos(a) * r);
        }
        return l;
    }

    // The same piece, longer or thinner: x, y and z of the mesh itself.
    static Piece P(string mesh, Vector3 at, Vector3 turn, Bit bit, float x, float y, float z) => new(mesh, at, turn, bit, true) { Stretch = new Vector3(x, y, z) };
    // A round log along x, its length and how thick it is.
    static Piece Log_(Vector3 at, Vector3 turn, float len, float thick) => P("LogAMeshLOD0", at, turn, Bit.Beam, len / 1.8f, thick / 0.32f, thick / 0.32f);
    // A straight branch along z.
    static Piece Rod(Vector3 at, Vector3 turn, float len, float thick = 1.4f) => P("BranchABMesh", at, turn, Bit.Stick, thick, thick, len / 0.71f);

    public static readonly Design[] All =
    {
        new()
        {
            Kind = Site.Altar, Title = "Altar", Hp = 1200, Leans = true, Mid = V(0, 1.3f, 0), Size = V(2.4f, 2.6f, 2.4f),
            Needs = new[] { (Rock, 6, Bit.Stone), (Stick, 8, Bit.Stick), (Bone, 4, Bit.Bone), (Skull, 1, Bit.Skull) },
            Pieces = new Piece[]
            {
                new("RockVariation0", V(0.74f, -0.09f, 0.42f), V(0, 20, 0), Bit.Stone, true, 1.9f), new("RockVariation2", V(0.06f, -0.08f, 0.84f), V(0, 95, 0), Bit.Stone, true, 1.9f),
                new("RockVariation5", V(-0.68f, -0.09f, 0.5f), V(0, 160, 0), Bit.Stone, true, 1.8f), new("RockVariation0", V(-0.72f, -0.11f, -0.4f), V(0, 215, 0), Bit.Stone, true, 1.9f),
                new("RockVariation2", V(0.02f, -0.09f, -0.82f), V(0, 270, 0), Bit.Stone, true, 1.8f), new("RockVariation5", V(0.72f, -0.09f, -0.46f), V(0, 330, 0), Bit.Stone, true, 1.9f),
                new("StickTentAMesh", V(0.114f, 0.449f, -0.004f), V(0, 150.156f, 0), Bit.Stick), new("PrayEffigyMesh", V(-0.483f, 0.441f, 0.044f), V(352.786f, 34.403f, 352.585f), Bit.Bone),
                new("SkullALOD00", V(-0.046f, 2.38f, -0.145f), V(0, 171.345f, 0), Bit.Skull, true), new("SkullJawA", V(-0.056f, 2.257f, -0.077f), V(0, 171.345f, 0), Bit.Skull, true),
            },
            Solid = new[] { (false, V(0.05f, 0.75f, 0.1f), V(0, 0, 0), V(0.6f, 1.5f, 0.6f)), (true, V(0, 1.2f, 0), V(0, 0, 0), V(1.5f, 2.4f, 1.5f)) },
            Cuts = new[] { (V(0, 0, 0), 2.2f, 2.2f, 1f) }, Round = Ring(2.3f, 8),
        },
        new()
        {
            Kind = Site.Tent, Title = "Tent", Hp = 350, Leans = true, Reach = 2, Mid = V(0, 1, 0), Size = V(3.3f, 2.1f, 3),
            Needs = new[] { (Stick, 14, Bit.Stick), (Rope, 1, Bit.Cord), (Cloth, 3, Bit.Cover) },
            Pieces = new Piece[] { new("HutAMesh", V(0, 0, 0), V(0, 0, 0)) }, Far = new Piece[] { new("HutALOD1Mesh", V(0, 0, 0), V(0, 0, 0)) }, Farther = new Piece[] { new("HutALOD2Mesh", V(0, 0, 0), V(0, 0, 0)) },
            Solid = new[]
            {
                (true, V(0.002f, 0.613f, -0.772f), V(0.925f, 0, 0.183f), V(2.253f, 1, 1.022f)), (false, V(0.004f, 0.046f, 0.046f), V(0.925f, 0, 0.183f), V(2.816f, 0.101f, 2.561f)),
                (false, V(0.002f, 0.777f, -0.118f), V(328.856f, 359.887f, 0.213f), V(2.445f, 0.101f, 2.65f)), (false, V(1.187f, 0.777f, 1.007f), V(0.925f, 0, 0.183f), V(0.11f, 1.686f, 0.073f)),
                (false, V(-1.195f, 0.853f, 1.055f), V(355.704f, 1.333f, 357.27f), V(0.11f, 1.686f, 0.073f)), (false, V(1.228f, 0.654f, 0.375f), V(328.008f, 359.883f, 0.215f), V(0.051f, 0.669f, 1.202f)),
                (false, V(-1.303f, 0.654f, 0.37f), V(328.008f, 359.883f, 347.39f), V(0.051f, 0.669f, 1.202f)),
            },
            Cuts = new[] { (V(0, 0.07f, -0.2f), 4f, 3.2f, 2f) }, Beds = new[] { (V(-0.55f, 0.1f, 1), 0f), (V(0.55f, 0.1f, 1), 0f) },
        },
        new()
        {
            Kind = Site.Hut, Title = "Large hut", Hp = 600, Leans = true, Reach = 3, Mid = V(0, 1.2f, 0), Size = V(5.4f, 2.6f, 3.6f),
            Needs = new[] { (Log, 4, Bit.Beam), (Stick, 12, Bit.Stick), (Rope, 2, Bit.Cord), (Cloth, 4, Bit.Cover) },
            Pieces = new Piece[] { new("HutBMesh", V(0, -0.014f, 0), V(0, 0, 0)) }, Far = new Piece[] { new("HutBLOD1Mesh", V(0, -0.014f, 0), V(0, 0, 0)) }, Farther = new Piece[] { new("HutBLOD2Mesh", V(0, -0.014f, 0), V(0, 0, 0)) },
            Solid = new[]
            {
                (false, V(0.089f, -0.094f, 0.005f), V(0, 0, 0), V(4.821f, 0.1f, 2.837f)), (false, V(1.36f, 0.891f, 0.005f), V(0, 0, 319.319f), V(3.494f, 0.1f, 2.837f)),
                (false, V(-1.05f, 0.935f, 0), V(1.625f, 0.34f, 36.097f), V(3.494f, 0.1f, 2.837f)), (false, V(0.175f, 0.794f, 1.421f), V(0, 0, 0), V(0.086f, 2.496f, 0.119f)),
                (false, V(0.175f, 0.794f, -1.19f), V(0, 0, 0), V(0.086f, 2.496f, 0.119f)), (true, V(0.003f, 0.276f, -0.03f), V(0, 0, 0), V(4.4f, 1.5f, 2.9f)),
            },
            Cuts = new[] { (V(0, -0.094f, 0), 6.2f, 4f, 2f) }, Beds = new[] { (V(-1.55f, 0, 1.25f), 0f), (V(-0.6f, 0, 1.25f), 0f), (V(0.75f, 0, 1.25f), 0f), (V(1.6f, 0, 1.25f), 0f) },
        },
        new()
        {
            Kind = Site.Trough, Title = "Feeding trough", Hp = 250, Leans = true, Mid = V(0, 0.35f, 0), Size = V(1.9f, 0.7f, 0.8f),
            Needs = new[] { (Stick, 4, Bit.Stick), (Log, 1, Bit.Beam) },
            Pieces = new Piece[]
            {
                new("BranchABMesh", V(0.62f, 0.02f, 0), V(0, 90, 0), Bit.Stick, true), new("BranchABMesh", V(-0.62f, 0.02f, 0), V(0, 90, 0), Bit.Stick, true),
                new("BranchABMesh", V(0.4f, 0.02f, 0), V(0, 90, 0), Bit.Stick, true), new("BranchABMesh", V(-0.4f, 0.02f, 0), V(0, 90, 0), Bit.Stick, true),
                new("trough", V(0, 0.04f, 0), V(0, 0, 0), Bit.Beam, true),
            },
            Solid = new[] { (false, V(0, 0.2f, 0), V(0, 0, 0), V(1.75f, 0.4f, 0.55f)) },
            Cuts = new[] { (V(0, 0, 0), 2.1f, 0.9f, 1f) }, Round = new[] { V(-0.5f, 0, 0.95f), V(0.5f, 0, 0.95f), V(-0.5f, 0, -0.95f), V(0.5f, 0, -0.95f), V(1.5f, 0, 0), V(-1.5f, 0, 0) },
        },
        new()
        {
            Kind = Site.Infirmary, Title = "Infirmary", Hp = 450, Leans = true, Reach = 2.5f, Mid = V(0, 1.1f, 0), Size = V(4.5f, 2.3f, 4.6f),
            Needs = new[] { (Stick, 14, Bit.Stick), (Rope, 2, Bit.Cord), (Cloth, 6, Bit.Cover) },
            Pieces = new Piece[] { new("branches_all_lp", V(0, 0, 0), V(0, 0, 0)), new("HutCTentWind", V(0, 0, 0), V(0, 0, 0), Bit.Cover) },
            Far = new Piece[] { new("HutCLOD1Mesh", V(0, 0, 0), V(0, 0, 0)) }, Farther = new Piece[] { new("HutCLOD2Mesh", V(0, 0, 0), V(0, 0, 0)) },
            Solid = new[]
            {
                (true, V(-0.03f, 0.638f, -1.126f), V(0, 0, 358.412f), V(4.049f, 1.5f, 1.686f)), (false, V(0, 1.716f, 0.574f), V(0, 0, 358.412f), V(4.049f, 0.068f, 1.143f)),
                (false, V(-0.016f, 1.139f, -0.91f), V(326.415f, 1.055f, 358.094f), V(4.049f, 0.068f, 2.221f)), (false, V(-0.047f, 0.007f, 0.183f), V(0, 0, 359.711f), V(4.049f, 0.068f, 3.252f)),
                (false, V(1.049f, 0.765f, 0.005f), V(0, 0, 358.412f), V(0.073f, 1.885f, 0.071f)), (false, V(-1.034f, 0.823f, 0.005f), V(0, 0, 358.412f), V(0.073f, 1.885f, 0.071f)),
                (false, V(-2.054f, 0.914f, 1.242f), V(355.374f, 0.129f, 358.407f), V(0.073f, 1.885f, 0.071f)), (false, V(2.044f, 0.779f, 1.246f), V(350.597f, 0.263f, 1.964f), V(0.073f, 1.885f, 0.071f)),
            },
            Cuts = new[] { (V(0, 0, -0.22f), 5.4f, 4.3f, 2f) }, Beds = new[] { (V(-1.5f, 0.03f, 1.4f), 0f), (V(0, 0.03f, 1.4f), 0f), (V(1.5f, 0.03f, 1.4f), 0f) }, Round = new[] { V(-0.8f, 0, 2.7f), V(0.8f, 0, 2.7f) },
        },
        new()
        {
            Kind = Site.Stake, Title = "Stake", Hp = 500, Mid = V(0, 1.3f, 0), Size = V(1.2f, 2.6f, 1),
            Needs = new[] { (Log, 1, Bit.Beam), (Rope, 3, Bit.Cord) },
            Pieces = new Piece[]
            {
                new("PlayerEffigyMesh", V(0, -0.161f, 0), V(0, 0, 0), Bit.Beam),
                new("PlayerEffigyMeshRopeA", V(-0.09f, 0.835f, -0.079f), V(0, 0, 0), Bit.Cord), new("PlayerEffigyMeshRopeB", V(0.097f, 0.825f, -0.079f), V(0, 0, 0), Bit.Cord),
                new("PlayerEffigyMeshRopeC", V(0.099f, 0.75f, -0.063f), V(0, 0, 0), Bit.Cord), new("PlayerEffigyMeshRopeD", V(-0.06f, 0.75f, -0.063f), V(0, 0, 0), Bit.Cord),
                new("PlayerEffigyMeshRopeA", V(-0.088f, 1.655f, -0.075f), V(0, 0, 0), Bit.Cord), new("PlayerEffigyMeshRopeB", V(0.094f, 1.645f, -0.075f), V(0, 0, 0), Bit.Cord),
                new("PlayerEffigyMeshRopeC", V(0.094f, 1.575f, -0.061f), V(0, 0, 0), Bit.Cord), new("PlayerEffigyMeshRopeD", V(-0.057f, 1.575f, -0.061f), V(0, 0, 0), Bit.Cord),
            },
            Solid = new[] { (false, V(0, 1.2f, 0), V(0, 0, 0), V(0.3f, 2.4f, 0.3f)) },
            Cuts = new[] { (V(0, 0, 0), 0.7f, 0.7f, 1f) }, Round = Ring(1.15f, 6),
        },
        new()
        {
            Kind = Site.Tower, Title = "Watchtower", Hp = 700, Reach = 3, Mid = V(-0.4f, 3, -0.8f), Size = V(5, 6, 3.4f),
            Needs = new[] { (Log, 5, Bit.Beam), (Stick, 10, Bit.Stick), (Rope, 3, Bit.Cord), (Cloth, 3, Bit.Cover) },
            Pieces = new Piece[] { new("LookOutTowerLOD0Mesh", V(0, 0, 0), V(0, 0, 0)) }, Far = new Piece[] { new("LookOutTowerLOD1Mesh", V(0, 0, 0), V(0, 0, 0)) }, Farther = new Piece[] { new("LookOutTowerLOD2Mesh", V(0, 0, 0), V(0, 0, 0)) },
            Solid = new[]
            {
                (false, V(-1.42f, 2.282f, 0.34f), V(357.495f, 0.088f, 355.965f), V(0.212f, 4.291f, 0.131f)), (false, V(-1.94f, 2.282f, -2.12f), V(358.362f, 0.082f, 356.05f), V(0.212f, 4.291f, 0.131f)),
                (false, V(1.41f, 2.282f, -0.3f), V(3.5f, 0.217f, 4.343f), V(0.212f, 4.291f, 0.131f)), (false, V(-0.44f, 4.273f, -0.21f), V(0, 13.52f, 0), V(1.908f, 0.273f, 0.729f)),
                (false, V(-0.86f, 4.273f, -1.15f), V(0, 330.223f, 0), V(1.908f, 0.273f, 0.729f)), (false, V(-1.24f, 4.273f, -0.76f), V(0, 283.785f, 0), V(1.908f, 0.273f, 0.729f)),
                (false, V(-1.21f, 6.479f, 0.25f), V(0, 283.785f, 0), V(0.059f, 4.085f, 0.099f)),
            },
            Cuts = new[] { (V(-1.42f, 0, 0.34f), 0.7f, 0.7f, 2f), (V(-1.94f, 0, -2.12f), 0.7f, 0.7f, 2f), (V(1.41f, 0, -0.3f), 0.7f, 0.7f, 2f) }, Round = new[] { V(-0.4f, 0, 1.8f) },
        },
        new()
        {
            Kind = Site.Temple, Title = "Temple", Hp = 1000, Reach = 4, Mid = V(0, 2.6f, -0.7f), Size = V(5.9f, 5.2f, 6.6f),
            Needs = new[] { (Log, 10, Bit.Beam), (Stick, 14, Bit.Stick), (Rope, 3, Bit.Cord), (Hide, 4, Bit.Cover) },
            Pieces = new Piece[]
            {
                new("HutDLOD0Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDPoleLOD0Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutRampLOD0Mesh", V(1.74f, 0.41f, -0.57f), V(5.058f, 7.259f, 3.309f)),
                new("HutDSkinWallsALOD0Mesh", V(0, 0, 0), V(0, 0, 0), Bit.Cover, true), new("HutDSkinWallsBLOD0Mesh", V(0, 0, 0), V(0, 0, 0), Bit.Cover, true),
                new("HutDSkinWallsCLOD0Mesh", V(0, 0, 0), V(0, 0, 0), Bit.Cover, true), new("HutDSkinWallsDLOD0Mesh", V(0, 0, 0), V(0, 0, 0), Bit.Cover, true),
            },
            Far = new Piece[]
            {
                new("HutDLOD1Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDPoleLOD1Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutRampLOD1Mesh", V(1.74f, 0.41f, -0.57f), V(5.058f, 7.259f, 3.309f)),
                new("HutDSkinWallsALOD1Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsBLOD1Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsCLOD1Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsDLOD1Mesh", V(0, 0, 0), V(0, 0, 0)),
            },
            Farther = new Piece[]
            {
                new("HutDLOD2Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDPoleLOD2Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutRampLOD2Mesh", V(1.74f, 0.41f, -0.57f), V(5.058f, 7.259f, 3.309f)),
                new("HutDSkinWallsALOD2Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsBLOD2Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsCLOD2Mesh", V(0, 0, 0), V(0, 0, 0)), new("HutDSkinWallsDLOD2Mesh", V(0, 0, 0), V(0, 0, 0)),
            },
            Solid = new[]
            {
                (false, V(-0.026f, 2.352f, -1.919f), V(359.33f, 176.944f, 359.994f), V(5.02f, 0.039f, 3.882f)), (false, V(1.343f, 3.884f, -2.086f), V(14.416f, 184.433f, 14.655f), V(2.356f, 0.039f, 4.247f)),
                (false, V(-0.197f, 4.385f, -2.078f), V(14.858f, 185.723f, 24.763f), V(1.274f, 0.039f, 4.214f)), (false, V(-1.35f, 4.462f, -1.986f), V(14.601f, 185.901f, 343.698f), V(1.274f, 0.039f, 4.214f)),
                (false, V(-0.919f, 3.275f, -0.061f), V(0.67f, 356.944f, 180.006f), V(0.155f, 2.193f, 0.143f)), (false, V(2.567f, 3.085f, -0.014f), V(0.67f, 356.944f, 180.006f), V(0.155f, 2.193f, 0.143f)),
                (false, V(2.296f, 2.708f, -4.013f), V(6.254f, 342.961f, 186.677f), V(0.155f, 1.251f, 0.143f)), (false, V(1.021f, 2.831f, -4.077f), V(354.731f, 341.073f, 177.983f), V(0.155f, 1.251f, 0.143f)),
                (false, V(-1.23f, 3.005f, -4.056f), V(4.491f, 345.453f, 199.918f), V(0.155f, 2.004f, 0.143f)), (false, V(-2.377f, 3.045f, -3.87f), V(4.491f, 345.453f, 175.888f), V(0.155f, 2.004f, 0.143f)),
                (false, V(-2.579f, 3.274f, -0.067f), V(0.67f, 356.944f, 180.006f), V(0.155f, 2.193f, 0.143f)), (false, V(2.569f, 1.018f, -0.038f), V(0.67f, 356.944f, 180.006f), V(0.155f, 2.193f, 0.143f)),
                (false, V(-0.905f, 1.152f, -0.064f), V(359.33f, 176.944f, 179.994f), V(0.054f, 2.193f, 0.072f)), (false, V(2.441f, 1.078f, -4.183f), V(7.779f, 0.985f, 183.678f), V(0.108f, 1.949f, 0.076f)),
                (false, V(0.968f, 1.17f, -4.05f), V(3.692f, 0.608f, 181.858f), V(0.135f, 2.184f, 0.106f)), (false, V(-2.404f, 1.055f, -2.027f), V(2.209f, 175.638f, 180.824f), V(0.108f, 1.949f, 3.857f)),
                (false, V(2.546f, 1.169f, -1.985f), V(2.204f, 180.347f, 176.353f), V(0.108f, 1.949f, 3.857f)), (false, V(-1.53f, 1.01f, -0.08f), V(1.49f, 0.503f, 182.322f), V(2.13f, 2.205f, 0.076f)),
                (false, V(-0.062f, 1.186f, 1.293f), V(0.568f, 269.476f, 315.012f), V(3.949f, 0.117f, 1.612f)),
            },
            Cuts = new[] { (V(0.01f, 0, -1.88f), 6.4f, 6f, 3f), (V(-0.14f, 0, 1.58f), 3f, 4f, 3f) }, Round = new[] { V(-2.6f, 0, 3.4f), V(2.4f, 0, 3.2f), V(-1.3f, 0, 4.6f), V(0, 0, 4.9f), V(1.3f, 0, 4.6f), V(-2.6f, 0, 4.9f), V(2.6f, 0, 4.9f), V(0, 0, 6.1f) },
        },
        // An open shed of logs, with its back to the weather.
        new()
        {
            Kind = Site.Storehouse, Title = "Storehouse", Hp = 700, Reach = 2.5f, Mid = V(0, 1.15f, 0), Size = V(3.9f, 2.5f, 2.9f),
            Needs = new[] { (Rock, 4, Bit.Stone), (Log, 9, Bit.Beam), (Stick, 8, Bit.Stick) },
            Pieces = new[]
            {
                P("RockVariation0", V(1.62f, -0.03f, 1.02f), V(0, 20, 0), Bit.Stone, 1.5f, 1.5f, 1.5f), P("RockVariation2", V(-1.62f, -0.03f, 1.02f), V(0, 110, 0), Bit.Stone, 1.5f, 1.5f, 1.5f),
                P("RockVariation5", V(1.62f, -0.03f, -1.02f), V(0, 200, 0), Bit.Stone, 1.5f, 1.5f, 1.5f), P("RockVariation0", V(-1.62f, -0.03f, -1.02f), V(0, 290, 0), Bit.Stone, 1.5f, 1.5f, 1.5f),
                // The floor, the posts, the walls and the roof.
                P("LogHalfAMeshLOD0", V(0, 0.06f, 0.72f), V(0, 90, 0), Bit.Beam, 0.94f, 0.6f, 0.85f), P("LogHalfAMeshLOD0", V(0, 0.06f, 0), V(0, 270, 0), Bit.Beam, 0.94f, 0.6f, 0.85f), P("LogHalfAMeshLOD0", V(0, 0.06f, -0.72f), V(0, 90, 0), Bit.Beam, 0.94f, 0.6f, 0.85f),
                Log_(V(1.6f, 1.0f, 1.02f), V(0, 0, 90), 2.3f, 0.2f), Log_(V(-1.6f, 1.0f, 1.02f), V(0, 0, 90), 2.3f, 0.2f), Log_(V(1.6f, 0.72f, -1.02f), V(0, 0, 90), 1.7f, 0.2f), Log_(V(-1.6f, 0.72f, -1.02f), V(0, 0, 90), 1.7f, 0.2f),
                Log_(V(0, 0.33f, -1.12f), V(0, 0, 0), 3.5f, 0.24f), Log_(V(0.02f, 0.56f, -1.13f), V(40, 180, 0), 3.5f, 0.24f), Log_(V(-0.02f, 0.79f, -1.12f), V(80, 0, 0), 3.5f, 0.24f), Log_(V(0.01f, 1.02f, -1.13f), V(120, 180, 0), 3.5f, 0.24f), Log_(V(0, 1.25f, -1.12f), V(160, 0, 0), 3.5f, 0.24f),
                Log_(V(1.72f, 0.33f, -0.05f), V(0, 90, 0), 2.2f, 0.22f), Log_(V(1.72f, 0.55f, -0.05f), V(50, 270, 0), 2.2f, 0.22f), Log_(V(-1.72f, 0.33f, -0.05f), V(0, 90, 0), 2.2f, 0.22f), Log_(V(-1.72f, 0.55f, -0.05f), V(50, 270, 0), 2.2f, 0.22f),
                Log_(V(0, 2.08f, 1.02f), V(0, 0, 0), 3.9f, 0.18f), Log_(V(0, 1.5f, -1.02f), V(0, 180, 0), 3.9f, 0.18f),
                P("LogHalfAMeshLOD0", V(1.52f, 1.96f, 0), V(344.2f, 0, 180), Bit.Beam, 1.02f, 0.42f, 0.74f), P("LogHalfAMeshLOD0", V(0.76f, 1.97f, 0.03f), V(15.8f, 180, 180), Bit.Beam, 1.02f, 0.42f, 0.74f), P("LogHalfAMeshLOD0", V(0, 1.96f, -0.02f), V(344.2f, 0, 180), Bit.Beam, 1.02f, 0.42f, 0.74f),
                P("LogHalfAMeshLOD0", V(-0.76f, 1.97f, 0.02f), V(15.8f, 180, 180), Bit.Beam, 1.02f, 0.42f, 0.74f), P("LogHalfAMeshLOD0", V(-1.52f, 1.96f, 0), V(344.2f, 0, 180), Bit.Beam, 1.02f, 0.42f, 0.74f),
                // A rack to hang things from, and what the stock is kept in.
                Rod(V(0, 1.62f, 0.95f), V(0, 90, 0), 3.3f), Rod(V(1.42f, 1.72f, 1.02f), V(310, 90, 0), 0.7f), Rod(V(-1.42f, 1.72f, 1.02f), V(310, 270, 0), 0.7f), Rod(V(1.72f, 0.95f, -0.05f), V(0, 0, 0), 2.1f), Rod(V(-1.72f, 0.95f, -0.05f), V(0, 0, 0), 2.1f),
                Rod(V(0.3f, 0.92f, -0.84f), V(0, 90, 0), 2.5f, 1.8f), Rod(V(0.3f, 0.92f, -0.62f), V(0, 90, 0), 2.5f, 1.8f), Rod(V(0.3f, 0.9f, -0.73f), V(0, 90, 0), 2.5f, 1.8f),
                P("CrateMesh", V(-1.02f, 0.39f, -0.62f), V(0, 4, 0), Bit.Beam, 1, 1, 1), P("CrateMesh", V(-1.05f, 0.79f, -0.65f), V(0, 356, 0), Bit.Beam, 0.94f, 0.94f, 0.94f), P("CrateMesh", V(-1.3f, 0.39f, 0.3f), V(0, 86, 0), Bit.Beam, 1, 1, 1),
                P("BigPotMesh", V(1.28f, 0.17f, 0.42f), V(0, 30, 0), Bit.Stone, 0.72f, 0.72f, 0.72f), P("BigPotLidMesh", V(1.28f, 0.17f, 0.42f), V(0, 30, 0), Bit.Stone, 0.72f, 0.72f, 0.72f),
            },
            Solid = new[]
            {
                (false, V(0, 0.09f, 0), V(0, 0, 0), V(3.5f, 0.18f, 2.2f)), (false, V(0, 0.8f, -1.12f), V(0, 0, 0), V(3.5f, 1.4f, 0.26f)), (false, V(1.72f, 0.5f, 0), V(0, 0, 0), V(0.24f, 0.9f, 2.3f)), (false, V(-1.72f, 0.5f, 0), V(0, 0, 0), V(0.24f, 0.9f, 2.3f)),
                (false, V(0, 1.97f, 0), V(344.2f, 0, 0), V(3.9f, 0.14f, 2.9f)), (false, V(1.6f, 1, 1.02f), V(0, 0, 0), V(0.2f, 2.2f, 0.2f)), (false, V(-1.6f, 1, 1.02f), V(0, 0, 0), V(0.2f, 2.2f, 0.2f)),
                (true, V(0, 0.8f, -0.1f), V(0, 0, 0), V(3.4f, 1.4f, 2.2f)),
            },
            Cuts = new[] { (V(0, 0, -0.1f), 4.3f, 3f, 2f) }, Round = new[] { V(-1.1f, 0, 1.9f), V(1.1f, 0, 1.9f), V(0, 0, 2f) },
        },
        // Four posts, a cloth against the rain, a table and a block to work on.
        new()
        {
            Kind = Site.Workshop, Title = "Workshop", Hp = 450, Reach = 2.5f, Mid = V(0, 1.15f, 0), Size = V(3.7f, 2.4f, 3),
            Needs = new[] { (Log, 6, Bit.Beam), (Stick, 8, Bit.Stick), (Cloth, 4, Bit.Cover) },
            Pieces = new[]
            {
                Log_(V(1.6f, 1.02f, 1.15f), V(0, 0, 90), 2.4f, 0.19f), Log_(V(-1.6f, 1.05f, 1.15f), V(0, 0, 88), 2.45f, 0.19f), Log_(V(1.6f, 0.85f, -1.15f), V(0, 0, 91), 2.05f, 0.19f), Log_(V(-1.6f, 0.86f, -1.15f), V(0, 0, 90), 2.05f, 0.19f),
                // The table.
                P("LogHalfAMeshLOD0", V(-0.45f, 0.851f, -0.29f), V(0, 90, 0), Bit.Beam, 0.54f, 0.54f, 0.52f), P("LogHalfAMeshLOD0", V(-0.45f, 0.851f, -0.66f), V(0, 270, 0), Bit.Beam, 0.54f, 0.54f, 0.52f),
                P("LogPlankHalfAMesh_LOD0", V(0.3f, 0.41f, -0.2f), V(90, 0, 0), Bit.Beam, 0.6f, 0.6f, 0.64f), P("LogPlankHalfAMesh_LOD0", V(0.3f, 0.41f, -0.72f), V(270, 180, 0), Bit.Beam, 0.6f, 0.6f, 0.64f),
                P("LogPlankHalfAMesh_LOD0", V(-1.2f, 0.41f, -0.2f), V(90, 0, 0), Bit.Beam, 0.6f, 0.6f, 0.64f), P("LogPlankHalfAMesh_LOD0", V(-1.2f, 0.41f, -0.72f), V(270, 180, 0), Bit.Beam, 0.6f, 0.6f, 0.64f),
                P("ChoppingBlockMesh", V(1.05f, 0, 0.2f), V(0, 40, 0), Bit.Beam, 1.1f, 1.1f, 1.1f), P("CrateMesh", V(1.08f, 0.19f, -0.92f), V(0, 4, 0), Bit.Beam, 0.9f, 0.9f, 0.9f),
                // What the cloth hangs from.
                Rod(V(0, 2.14f, 1.15f), V(0, 90, 0), 3.6f, 1.9f), Rod(V(0, 1.8f, -1.15f), V(0, 90, 0), 3.6f, 1.9f), Rod(V(1.6f, 1.96f, 0), V(8.4f, 180, 0), 2.6f, 1.6f), Rod(V(-1.6f, 1.98f, 0), V(8.4f, 180, 0), 2.6f, 1.6f),
                Rod(V(1.35f, 1.85f, 1.15f), V(315, 90, 0), 0.75f), Rod(V(-1.35f, 1.87f, 1.15f), V(315, 270, 0), 0.75f), Rod(V(1.35f, 1.5f, -1.15f), V(315, 90, 0), 0.75f), Rod(V(-1.35f, 1.51f, -1.15f), V(315, 270, 0), 0.75f),
                new Piece("awning", V(0, 0, 0), V(0, 0, 0), Bit.Cover, true),
            },
            Solid = new[]
            {
                (false, V(-0.45f, 0.45f, -0.47f), V(0, 0, 0), V(2.1f, 0.95f, 0.78f)), (false, V(1.05f, 0.25f, 0.2f), V(0, 0, 0), V(0.5f, 0.5f, 0.5f)), (false, V(1.08f, 0.19f, -0.92f), V(0, 4, 0), V(0.92f, 0.38f, 0.44f)),
                (false, V(1.6f, 1.02f, 1.15f), V(0, 0, 0), V(0.2f, 2.3f, 0.2f)), (false, V(-1.6f, 1.02f, 1.15f), V(0, 0, 0), V(0.2f, 2.3f, 0.2f)), (false, V(1.6f, 0.85f, -1.15f), V(0, 0, 0), V(0.2f, 2, 0.2f)), (false, V(-1.6f, 0.85f, -1.15f), V(0, 0, 0), V(0.2f, 2, 0.2f)),
            },
            Cuts = new[] { (V(-0.1f, 0, -0.55f), 3.3f, 1.4f, 1f), (V(1.05f, 0, 0.2f), 0.8f, 0.8f, 1f) }, Round = new[] { V(-0.45f, 0, 0.5f), V(0.35f, 0, 0.75f), V(-1.1f, 0, 0.55f), V(0, 0, 1.9f) },
        },
        // The pot everyone eats from.
        new()
        {
            Kind = Site.Kitchen, Title = "Cooking pot", Hp = 400, Leans = true, Reach = 2, Mid = V(0, 1.05f, 0), Size = V(3.4f, 2.1f, 2.4f),
            Needs = new[] { (Rock, 8, Bit.Stone), (Stick, 6, Bit.Stick), (Log, 2, Bit.Beam) },
            Pieces = new[]
            {
                P("CannibalCampFireCMesh", V(0, 0.17f, 0), V(0, 0, 0), Bit.Stone, 0.8f, 0.8f, 0.86f), P("BigPotMesh", V(0, 0.17f, 0), V(0, 0, 0), Bit.Stone, 0.95f, 0.95f, 0.95f),
                Rod(V(0.42f, 1.02f, 0.24f), V(293, 240, 0), 2.35f, 1.7f), Rod(V(-0.42f, 1.02f, 0.24f), V(293, 120, 0), 2.35f, 1.7f), Rod(V(0, 1.02f, -0.48f), V(293, 0, 0), 2.35f, 1.7f),
                Rod(V(0.1f, 0.12f, 0.32f), V(0, 60, 20), 0.75f), Rod(V(-0.2f, 0.13f, 0.28f), V(4, 330, 0), 0.7f), Rod(V(0.05f, 0.14f, -0.32f), V(0, 100, 0), 0.75f),
                P("BenchMesh", V(1.42f, 0, 0.05f), V(0, 6, 0), Bit.Beam, 0.9f, 1, 0.85f), P("BenchMesh", V(-1.42f, 0, -0.05f), V(0, 175, 0), Bit.Beam, 0.9f, 1, 0.85f),
            },
            Solid = new[] { (false, V(0, 0.55f, 0), V(0, 0, 0), V(0.8f, 1.1f, 0.8f)), (false, V(1.42f, 0.15f, 0.05f), V(0, 6, 0), V(0.5f, 0.32f, 1.6f)), (false, V(-1.42f, 0.15f, -0.05f), V(0, 175, 0), V(0.5f, 0.32f, 1.6f)) },
            Cuts = new[] { (V(0, 0, 0), 1.6f, 1.6f, 1f), (V(1.42f, 0, 0.05f), 0.6f, 1.7f, 1f), (V(-1.42f, 0, -0.05f), 0.6f, 1.7f, 1f) },
            Round = new[] { V(0, 0, 1.2f), V(0, 0, -1.2f), V(0.75f, 0, 1.15f), V(-0.75f, 0, -1.15f), V(-0.75f, 0, 1.15f), V(0.75f, 0, -1.15f), V(1.95f, 0, 0), V(-1.95f, 0, 0) },
        },
        // An open coffin between stones, waiting for one of them.
        new()
        {
            Kind = Site.Grave, Title = "Grave", Hp = 400, Leans = true, Reach = 1.6f, Mid = V(0, 0.55f, -0.1f), Size = V(1.6f, 1.3f, 2.9f),
            Needs = new[] { (Rock, 8, Bit.Stone), (Log, 1, Bit.Beam), (Stick, 3, Bit.Stick) },
            Pieces = new[]
            {
                P("RockVariation0", V(0.56f, 0.04f, 0.85f), V(0, 20, 0), Bit.Stone, 1.45f, 1.45f, 1.45f), P("RockVariation2", V(0.6f, 0.04f, 0.28f), V(0, 95, 0), Bit.Stone, 1.45f, 1.45f, 1.45f), P("RockVariation5", V(0.57f, 0.04f, -0.3f), V(0, 160, 0), Bit.Stone, 1.45f, 1.45f, 1.45f),
                P("RockVariation0", V(0.55f, 0.04f, -0.87f), V(0, 215, 0), Bit.Stone, 1.45f, 1.45f, 1.45f), P("RockVariation2", V(-0.55f, 0.04f, 0.82f), V(0, 250, 0), Bit.Stone, 1.45f, 1.45f, 1.45f), P("RockVariation5", V(-0.6f, 0.04f, 0.24f), V(0, 300, 0), Bit.Stone, 1.45f, 1.45f, 1.45f),
                P("RockVariation0", V(-0.56f, 0.04f, -0.34f), V(0, 330, 0), Bit.Stone, 1.45f, 1.45f, 1.45f), P("RockVariation2", V(-0.55f, 0.04f, -0.88f), V(0, 10, 0), Bit.Stone, 1.45f, 1.45f, 1.45f),
                P("CoffinAMesh", V(0, -0.14f, 0), V(0, 0, 0), Bit.Beam, 1, 1, 1),
                Rod(V(0, 0.5f, -1.27f), V(272, 0, 0), 1.55f, 2.6f), Rod(V(0, 0.88f, -1.2f), V(2, 90, 0), 0.82f, 2.4f), Rod(V(0.02f, 0.84f, -1.23f), V(40, 88, 0), 0.4f, 1.6f),
            },
            Solid = new[] { (false, V(0, 0.12f, 0), V(0, 0, 0), V(0.75f, 0.34f, 2.05f)), (false, V(0, 0.5f, -1.27f), V(0, 0, 0), V(0.16f, 1.4f, 0.16f)) },
            Cuts = new[] { (V(0, 0, -0.1f), 1.5f, 2.7f, 1f) }, Round = new[] { V(0, 0, 1.75f), V(1.25f, 0, 0.7f), V(-1.25f, 0, 0.7f), V(1.25f, 0, -0.5f), V(-1.25f, 0, -0.5f), V(0.8f, 0, 1.7f), V(-0.8f, 0, 1.7f) },
        },
    };

    public static Design Of(int recipe) => (recipe - 7420802) is var n && n >= 0 && n % 2 == 0 && n / 2 < All.Length ? All[n / 2] : null;
}
