using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds an enclosed level from LevelData at runtime: walls, floor, ceiling,
// lights, doors, secrets, items, enemies and the player. Also tracks stats,
// enemy pathfinding (flow field toward the player) and level completion.
public class LevelBuilder : MonoBehaviour
{
    [Range(1, 4)] public int level = 1;
    public static LevelBuilder Instance { get; private set; }
    public const float Cell = 3f;

    public string LevelName { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public float CeilingHeight { get; private set; }
    public int Kills, TotalKills, Items, TotalItems, Secrets, TotalSecrets;
    public bool Completed { get; private set; }
    public float Elapsed => (Completed ? endTime : Time.time) - startTime;

    private char[,] map;
    private bool[,] solid;
    private Door[,] doors;
    private int[,] dist;
    public bool[,] Seen { get; private set; }
    public bool SeenDirty { get; set; }
    private Vector2Int playerCell = new Vector2Int(-999, -999);
    private bool dirty = true;
    private float startTime, endTime, nextAcid;
    private readonly List<Terrorist> enemies = new List<Terrorist>();
    private readonly List<UFO> ufos = new List<UFO>();
    private readonly Dictionary<Material, List<CombineInstance>> batches = new Dictionary<Material, List<CombineInstance>>();
    private readonly Queue<Vector2Int> queue = new Queue<Vector2Int>();
    private GameAssets assets;
    private PlayerController player;

    private class Theme
    {
        public string wall, accent, floor, ceiling, crate, door;
        public Color light, ambient, fog;
        public float height, fogDensity = .02f;
        public float boost = 1;                 // lamp brightness multiplier (tall rooms need more)
    }

    private static Theme ThemeFor(int level)
    {
        switch (level)
        {
            case 2: return new Theme { wall = "Container", accent = "Steel", floor = "Deck", ceiling = "Iron", crate = "Container", door = "Paint", height = 5, light = new Color(.75f, .88f, 1f), ambient = new Color(.09f, .1f, .13f), fog = new Color(.03f, .04f, .06f) };
            case 3: return new Theme { wall = "Steel", accent = "Concrete", floor = "Deck", ceiling = "Ink", crate = "Container", door = "Paint", height = 5, light = new Color(.8f, 1f, .78f), ambient = new Color(.07f, .1f, .08f), fog = new Color(.02f, .05f, .03f) };
            case 4: return new Theme { wall = "Steel", accent = "Container", floor = "Deck", ceiling = "Ink", crate = "Container", door = "Red", height = 8, light = new Color(1f, .7f, .6f), ambient = new Color(.1f, .07f, .07f), fog = new Color(.06f, .02f, .02f), fogDensity = .011f, boost = 1.9f };
            default: return new Theme { wall = "Concrete", accent = "Steel", floor = "Paving", ceiling = "Iron", crate = "Container", door = "Paint", height = 4.2f, light = new Color(1f, .86f, .65f), ambient = new Color(.1f, .09f, .08f), fog = new Color(.05f, .04f, .03f) };
        }
    }

    // ---------------- coordinates ----------------
    public Vector3 World(int x, int row) => new Vector3(x * Cell, 0, (Height - 1 - row) * Cell);
    public Vector2Int CellOf(Vector3 p) => new Vector2Int(Mathf.RoundToInt(p.x / Cell), Height - 1 - Mathf.RoundToInt(p.z / Cell));
    private bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Width && c.y < Height;
    private static bool IsWall(char c) => c == '#' || c == '%' || c == 'S' || c == 'X';
    public bool IsOpen(Vector3 p) { var c = CellOf(p); return InBounds(c) && !IsWall(map[c.x, c.y]); }

    // Set before adding a LevelBuilder to build that level as scenery only (main menu backdrop):
    // no player, enemies, HUD or music.
    public static int ShowcaseLevel;
    public bool Showcase { get; private set; }
    public Vector3 SpawnPoint { get; private set; }

    private void Awake()
    {
        if (ShowcaseLevel > 0) { Showcase = true; level = ShowcaseLevel; ShowcaseLevel = 0; }
        Instance = this;
        Time.timeScale = 1;
        assets = GameAssets.Get();
        int index = Mathf.Clamp(level, 1, LevelData.Maps.Length) - 1;
        LevelName = LevelData.Names[index];
        var rows = LevelData.Maps[index];
        Height = rows.Length; Width = rows[0].Length;
        map = new char[Width, Height];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                map[x, y] = x < rows[y].Length ? rows[y][x] : '#';
        solid = new bool[Width, Height];
        doors = new Door[Width, Height];
        dist = new int[Width, Height];
        Seen = new bool[Width, Height];

        if (!Showcase)
        {
            RunState.lastLevel = SceneManager.GetActiveScene().name;
            if (RunState.carried == null) RunState.NewGame(level);
        }
        Build(ThemeFor(level));
        startTime = Time.time;
        if (Showcase) return;
        gameObject.AddComponent<Hud>();
        if (assets.music != null)
        {
            var music = gameObject.AddComponent<AudioSource>();
            music.clip = assets.music; music.loop = true; music.volume = .45f; music.spatialBlend = 0; music.Play();
        }
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    // ---------------- building ----------------
    private void Box(Material m, Vector3 center, Vector3 size)
    {
        if (m == null) return;
        if (!batches.TryGetValue(m, out var list)) batches[m] = list = new List<CombineInstance>();
        list.Add(new CombineInstance { mesh = Fx.Cube, transform = Matrix4x4.TRS(center, Quaternion.identity, size) });
    }

    private void Flush(Transform parent)
    {
        foreach (var pair in batches)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = pair.Key.name + " batch" };
            mesh.CombineMeshes(pair.Value.ToArray(), true, true);
            mesh.RecalculateBounds();
            var go = new GameObject(pair.Key.name);
            go.layer = Layers.Solid;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }
        batches.Clear();
    }

    private GameObject Block(string name, Material m, Vector3 center, Vector3 size, Transform parent)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = Layers.Solid;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    private void Build(Theme theme)
    {
        float H = CeilingHeight = theme.height;
        var root = new GameObject("Level Geometry").transform;
        var things = new GameObject("Things").transform;
        Material wall = assets.Surface(theme.wall), accent = assets.Surface(theme.accent), floor = assets.Surface(theme.floor);
        Material ceiling = assets.Surface(theme.ceiling), crate = assets.Surface(theme.crate), doorMat = assets.Surface(theme.door);
        Material acid = Fx.Glow(new Color(.25f, .85f, .15f), 1.4f);
        Material lamp = Fx.Glow(theme.light, 1.6f);
        Material brokenLamp = Fx.Solid(new Color(.12f, .12f, .12f));

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = theme.ambient * .12f * (theme.boost > 1 ? 2.2f : 1);      // dark: the lamps do the lighting
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = theme.fogDensity * 1.5f;
        RenderSettings.fogColor = theme.fog;
        RenderSettings.skybox = null;
        RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
        RenderSettings.reflectionIntensity = 0;                     // no sky reflections brightening the walls

        // dim directional "fill" so nothing is pitch black
        var sun = new GameObject("Fill Light (Directional)").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = .008f; sun.color = Color.Lerp(theme.light, new Color(.6f, .7f, 1f), .5f);
        sun.shadows = LightShadows.None;
        sun.transform.rotation = Quaternion.Euler(55, -35, 0);

        Vector3 spawn = Vector3.zero;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                char c = map[x, y];
                Vector3 p = World(x, y);
                var cell = new Vector2Int(x, y);
                if (IsWall(c))
                {
                    solid[x, y] = true;
                    if (!TouchesOpen(x, y)) continue;
                    if (c == '#') Box(wall, p + Vector3.up * H / 2, new Vector3(Cell, H, Cell));
                    else if (c == '%') Box(accent, p + Vector3.up * H / 2, new Vector3(Cell, H, Cell));
                    else if (c == 'S')
                    {
                        Box(floor, p + Vector3.down * .1f, new Vector3(Cell, .2f, Cell));       // floor + ceiling behind the secret wall
                        Box(ceiling, p + Vector3.up * (H + .1f), new Vector3(Cell, .2f, Cell));
                        var s = Block("Secret", accent, p + Vector3.up * H / 2, new Vector3(Cell, H, Cell), root);
                        s.AddComponent<SecretWall>().Init(cell, H);
                        TotalSecrets++;
                    }
                    else if (c == 'X') BuildExit(p, H, wall, root);
                    continue;
                }

                // floor + ceiling
                if (c == '~') Box(acid, p + Vector3.down * .15f, new Vector3(Cell, .2f, Cell));
                else Box(floor, p + Vector3.down * .1f, new Vector3(Cell, .2f, Cell));
                Box(ceiling, p + Vector3.up * (H + .1f), new Vector3(Cell, .2f, Cell));

                switch (c)
                {
                    case 'P': spawn = p; break;
                    case 'o':
                        solid[x, y] = true;
                        float tall = (x * 7 + y * 13) % 3 == 0 ? 3.2f : 2.2f;
                        Box(crate, p + Vector3.up * tall / 2, new Vector3(Cell * .82f, tall, Cell * .82f));
                        break;
                    case 'l':
                    case '!':
                    {
                        // about a third of the ceiling lamps are broken (dark), some flicker: leaves dark patches for the flashlight
                        int roll = Hash(x, y, 31) % 100;
                        if (c == 'l' && roll < 20 && !Showcase)
                        {
                            Box(brokenLamp, p + Vector3.up * (H - .03f), new Vector3(1.3f, .08f, 1.3f));
                            break;
                        }
                        Box(lamp, p + Vector3.up * (H - .03f), new Vector3(1.3f, .08f, 1.3f));
                        var l = Fx.Lamp(things, p + Vector3.up * (H - .5f), theme.light, (Cell * 2.2f + H * .45f) * Mathf.Sqrt(theme.boost), 6.5f * theme.boost);
                        if (c == '!' || roll > 85) l.gameObject.AddComponent<Flicker>();
                        break;
                    }
                    case 'e': case 'n': case 't':                       // coloured room lamps: red / blue / green
                    {
                        Color lc = LampColor(c);
                        Box(Fx.Glow(lc, 1.8f), p + Vector3.up * (H - .03f), new Vector3(1.3f, .08f, 1.3f));
                        Box(Fx.Glow(lc, .7f), p + Vector3.up * .012f, new Vector3(1.6f, .02f, .12f));   // floor marker
                        Box(Fx.Glow(lc, .7f), p + Vector3.up * .012f, new Vector3(.12f, .02f, 1.6f));
                        Fx.Lamp(things, p + Vector3.up * (H - .5f), lc, (Cell * 2.2f + H * .45f) * Mathf.Sqrt(theme.boost), 7f * theme.boost);
                        break;
                    }
                    case '~':
                        if ((x + y) % 3 == 0) Fx.Lamp(things, p + Vector3.up * .7f, new Color(.3f, 1f, .2f), 6, 1.4f);
                        break;
                    case 'D': case '1': case '2': case '3':
                        BuildDoor(c, cell, p, H, doorMat, root);
                        break;
                    default:
                        Spawn(c, p, H, things);
                        break;
                }
            }
        }
        Decorate(H, accent, theme, things);
        Flush(root);
        SpawnPoint = spawn;
        if (Showcase) return;

        var loadout = RunState.carried != null ? RunState.carried.Clone() : Loadout.ForLevel(level);
        float yaw = 0;
        player = PlayerController.Spawn(spawn + Vector3.up * .05f, yaw, loadout);
    }

    public static Color LampColor(char c) =>
        c == 'e' ? new Color(1f, .22f, .15f) : c == 'n' ? new Color(.25f, .55f, 1f) : new Color(.3f, 1f, .4f);

    private static int Hash(int x, int y, int salt)
    {
        unchecked { int h = x * 73856093 ^ y * 19349663 ^ salt * 83492791; h ^= h >> 13; h *= 1274126177; return h & 0x7fffffff; }
    }

    // Wall trim, panels, pipes, light strips, beams, stains and door hazard stripes.
    private void Decorate(float H, Material trim, Theme theme, Transform lights)
    {
        var screen = Fx.Textured("Screen", Color.white, 1.4f);
        var strip = Fx.Glow(theme.light, 1.1f);
        Color[] accentColors = { new Color(1f, .22f, .15f), new Color(.25f, .55f, 1f), new Color(.3f, 1f, .4f), new Color(1f, .7f, .15f), theme.light };
        Material[] accents = { Fx.Glow(new Color(1f, .22f, .15f), 1.3f), Fx.Glow(new Color(.25f, .55f, 1f), 1.3f), Fx.Glow(new Color(.3f, 1f, .4f), 1.3f), Fx.Glow(new Color(1f, .7f, .15f), 1.3f), strip };
        var warn = Fx.Textured("Warning", Color.white, .5f);
        var pipe = Fx.Textured("Pipe", Color.white, 0);
        var dark = Fx.Textured("Panel", Color.white, 0);
        var blood = Fx.Solid(new Color(.28f, .02f, .02f));
        var hazard = Fx.Textured("Hazard", Color.white, .25f);
        int[] dx = { 0, 0, -1, 1 }, dy = { -1, 1, 0, 0 };
        for (int y = 1; y < Height - 1; y++)
            for (int x = 1; x < Width - 1; x++)
            {
                char c = map[x, y];
                if (IsWall(c) || c == 'o' || "D123".IndexOf(c) >= 0) continue;
                Vector3 p = World(x, y);
                for (int d = 0; d < 4; d++)
                {
                    char nc = map[x + dx[d], y + dy[d]];
                    Vector3 n = new Vector3(dx[d], 0, -dy[d]);                 // toward the neighbour
                    Vector3 an = new Vector3(Mathf.Abs(n.x), 0, Mathf.Abs(n.z));
                    Vector3 along = new Vector3(an.z, 0, an.x);
                    Vector3 face = p + n * (Cell / 2);
                    if ("D123".IndexOf(nc) >= 0)
                    {
                        Box(hazard, p + n * (Cell / 2 - .35f) + Vector3.up * .01f, along * Cell * .9f + an * .5f + Vector3.up * .02f);
                        continue;
                    }
                    if (nc != '#' && nc != '%') continue;
                    Box(trim, face - n * .08f + Vector3.up * .18f, along * Cell + an * .16f + Vector3.up * .36f);
                    Box(trim, face - n * .06f + Vector3.up * (H - .22f), along * Cell + an * .12f + Vector3.up * .2f);
                    switch (Hash(x, y, d) % 9)
                    {
                        case 0:
                            Box(dark, face - n * .12f + Vector3.up * 1.4f, along * 1.4f + an * .24f + Vector3.up * .95f);
                            Box(screen, face - n * .25f + Vector3.up * 1.5f, along * 1.1f + an * .02f + Vector3.up * .5f);
                            Fx.Lamp(lights, face - n * .7f + Vector3.up * 1.6f, new Color(.4f, .95f, .8f), 4.5f, 1.6f);       // monitor glow
                            break;
                        case 1:
                            Box(pipe, face - n * .22f + along * .55f + Vector3.up * H / 2, along * .2f + an * .2f + Vector3.up * H);
                            Box(pipe, face - n * .22f - along * .2f + Vector3.up * H / 2, along * .14f + an * .14f + Vector3.up * H);
                            break;
                        case 2:
                        {
                            int ci = Hash(x, y, 5) % accents.Length;
                            Box(accents[ci], face - n * .04f + Vector3.up * 2.6f, along * 2.2f + an * .05f + Vector3.up * .12f);
                            Fx.Lamp(lights, face - n * .6f + Vector3.up * 2.5f, accentColors[ci], 5.5f, 2.2f);                  // light strip glow
                        }
                            break;
                        case 5: case 6:                                   // coloured running light just above the floor trim
                            Box(accents[(x / 5 + y / 5) % accents.Length], face - n * .17f + Vector3.up * .4f, along * Cell + an * .03f + Vector3.up * .06f);
                            break;
                        case 7:                                           // vertical coloured light bar
                        {
                            int ci = Hash(x, y, 6) % accents.Length;
                            Box(accents[ci], face - n * .05f + Vector3.up * H / 2, along * .14f + an * .05f + Vector3.up * (H - .8f));
                            Fx.Lamp(lights, face - n * .6f + Vector3.up * H / 2, accentColors[ci], 5f, 2f);                      // light bar glow
                        }
                            break;
                        case 3:
                            Box(pipe, face - n * .2f + Vector3.up * (H - .75f), along * Cell + an * .24f + Vector3.up * .24f);
                            break;
                        case 4:
                            Box(warn, face - n * .04f + Vector3.up * 1.7f, along * .6f + an * .03f + Vector3.up * .6f);
                            break;
                    }
                }
                if (y % 3 == 0) Box(trim, p + Vector3.up * (H - .18f), new Vector3(Cell, .32f, .4f));
                if (c == '.' && Hash(x, y, 99) % 11 == 0)
                {
                    float ox = (Hash(x, y, 7) % 100) / 100f - .5f, oz = (Hash(x, y, 8) % 100) / 100f - .5f;
                    Box(blood, p + new Vector3(ox, .005f, oz), new Vector3(1.1f + ox, .012f, .8f - oz * .5f));
                }
            }
    }

    private bool TouchesOpen(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if ((dx == 0) == (dy == 0)) continue;
                if (nx < 0 || ny < 0 || nx >= Width || ny >= Height) continue;
                if (!IsWall(map[nx, ny])) return true;
            }
        return false;
    }

    private void BuildDoor(char c, Vector2Int cell, Vector3 p, float H, Material mat, Transform root)
    {
        bool blockedLR = cell.x > 0 && cell.x < Width - 1 && (IsWall(map[cell.x - 1, cell.y]) || map[cell.x - 1, cell.y] == 'o') && (IsWall(map[cell.x + 1, cell.y]) || map[cell.x + 1, cell.y] == 'o');
        Vector3 size = blockedLR ? new Vector3(Cell, H, .45f) : new Vector3(.45f, H, Cell);
        var go = Block("Door", mat, p + Vector3.up * H / 2, size, root);
        int key = c == 'D' ? -1 : c - '1';
        if (key >= 0)
        {
            var glow = Fx.Glow(PlayerController.KeyColors[key], 3);
            foreach (float h in new[] { .9f, H - .8f })
            {
                var band = Fx.Shape(Fx.Cube, Vector3.zero, Vector3.one, glow, go.transform);
                band.transform.position = p + Vector3.up * h;
                band.transform.localScale = new Vector3(blockedLR ? .9f : 1.15f, .3f / H, blockedLR ? 1.15f : .9f);
            }
            Fx.Lamp(go.transform, Vector3.zero, PlayerController.KeyColors[key], 5, 2.5f).transform.position = p + Vector3.up * 1.5f + (blockedLR ? Vector3.back : Vector3.left) * .01f;
        }
        var door = go.AddComponent<Door>();
        door.Init(key, cell, H);
        doors[cell.x, cell.y] = door;
    }

    private void BuildExit(Vector3 p, float H, Material wall, Transform root)
    {
        var go = Block("Exit Switch", wall, p + Vector3.up * H / 2, new Vector3(Cell, H, Cell), root);
        go.AddComponent<ExitSwitch>();
        var panel = Fx.Glow(new Color(1f, .15f, .1f), 3);
        // a glowing panel on every face that touches the playable area
        foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            var c = CellOf(p + d * Cell);
            if (!InBounds(c) || IsWall(map[c.x, c.y])) continue;
            var face = Fx.Shape(Fx.Cube, Vector3.zero, Vector3.one, panel, go.transform);
            face.transform.position = p + d * (Cell / 2 + .02f) + Vector3.up * 1.4f;
            face.transform.rotation = Quaternion.LookRotation(d);
            face.transform.localScale = new Vector3(1.4f / Cell, 1f / H, .06f / Cell);
            var sign = Fx.Shape(Fx.Cube, Vector3.zero, Vector3.one, Fx.Glow(new Color(.2f, 1f, .3f), 3), go.transform);
            sign.transform.position = p + d * (Cell / 2 + .02f) + Vector3.up * (H - .6f);
            sign.transform.rotation = Quaternion.LookRotation(d);
            sign.transform.localScale = new Vector3(1.1f / Cell, .35f / H, .06f / Cell);
            Fx.Lamp(go.transform, Vector3.zero, new Color(1f, .3f, .2f), 6, 2).transform.position = p + d * (Cell / 2 + .8f) + Vector3.up * 1.6f;
        }
    }

    private void Spawn(char c, Vector3 p, float H, Transform things)
    {
        if (Showcase && "zhgfku".IndexOf(c) >= 0) return;
        switch (c)
        {
            case 'z': Enemy(EnemyKind.Shambler, p); break;
            case 'h': Enemy(EnemyKind.Hound, p); break;
            case 'g': Enemy(EnemyKind.Gunner, p); break;
            case 'f': Enemy(EnemyKind.Fiend, p); break;
            case 'k': Enemy(EnemyKind.Brute, p); break;
            case 'u':
            {
                float hover = Mathf.Clamp(H - 1.6f, 2.4f, 5.5f);
                var d = new GameObject("Attack Drone");
                d.transform.SetParent(things, true);
                d.transform.position = p + Vector3.up * hover;
                d.AddComponent<UFO>().Setup(hover);
                break;
            }
            case 'x': Barrel.Spawn(p); break;
            case '+': Pickup.Spawn(PickupKind.Stim, p, true); break;
            case '*': Pickup.Spawn(PickupKind.Medkit, p, true); break;
            case 'a': Pickup.Spawn(PickupKind.ArmorShard, p, true); break;
            case 'A': Pickup.Spawn(PickupKind.ArmorVest, p, true); break;
            case 'V': Pickup.Spawn(PickupKind.HeavyArmor, p, true); break;
            case 'c': Pickup.Spawn(PickupKind.Bullets, p, true); break;
            case 's': Pickup.Spawn(PickupKind.Shells, p, true); break;
            case 'm': Pickup.Spawn(PickupKind.Rockets, p, true); break;
            case 'W': Pickup.Spawn(PickupKind.Shotgun, p, true); break;
            case 'G': Pickup.Spawn(PickupKind.Chaingun, p, true); break;
            case 'L': Pickup.Spawn(PickupKind.Launcher, p, true); break;
            case 'Q': Pickup.Spawn(PickupKind.Rifle, p, true); break;
            case 'R': Pickup.Spawn(PickupKind.RedKey, p, false); break;
            case 'Y': Pickup.Spawn(PickupKind.YellowKey, p, false); break;
            case 'B': Pickup.Spawn(PickupKind.BlueKey, p, false); break;
        }
    }

    private void Enemy(EnemyKind kind, Vector3 p)
    {
        if (assets.zombie == null) return;
        int seed = Mathf.RoundToInt(p.x * 3 + p.z * 7);
        var go = Instantiate(assets.zombie, p, Quaternion.Euler(0, (seed * 97) % 360, 0));
        go.name = kind.ToString();
        go.GetComponent<Terrorist>().Setup(kind);
    }

    public void Register(Terrorist t) { enemies.Add(t); TotalKills++; }
    public void Register(UFO u) { ufos.Add(u); TotalKills++; }
    public void OnKill() { Kills++; RunState.totalKills++; }
    public void MarkDirty() => dirty = true;

    public void FoundSecret(Vector2Int cell)
    {
        Secrets++; RunState.totalSecrets++;
        map[cell.x, cell.y] = '.';
        solid[cell.x, cell.y] = false;
        dirty = true;
        if (Hud.Instance != null) Hud.Instance.Message("A SECRET AREA!", 4);
    }

    // ---------------- pathfinding ----------------
    private bool Walkable(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || solid[x, y]) return false;
        var d = doors[x, y];
        return d == null || d.IsOpen || d.key < 0;     // monsters can open normal doors
    }

    private void Rebuild()
    {
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) dist[x, y] = -1;
        if (!InBounds(playerCell)) return;
        dist[playerCell.x, playerCell.y] = 0;
        queue.Clear();
        queue.Enqueue(playerCell);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = c.x + dx, ny = c.y + dy;
                    if (!Walkable(nx, ny) || dist[nx, ny] >= 0) continue;
                    if (dx != 0 && dy != 0 && (!Walkable(c.x + dx, c.y) || !Walkable(c.x, c.y + dy))) continue;
                    dist[nx, ny] = dist[c.x, c.y] + 1;
                    queue.Enqueue(new Vector2Int(nx, ny));
                }
        }
    }

    // Where an enemy at 'from' should walk next to reach the player.
    public Vector3 NextStep(Vector3 from)
    {
        var c = CellOf(from);
        if (!InBounds(c) || dist[c.x, c.y] <= 0) return player != null ? player.transform.position : from;
        Vector2Int best = c; int bestD = dist[c.x, c.y];
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = c.x + dx, ny = c.y + dy;
                if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= Width || ny >= Height) continue;
                int d = dist[nx, ny];
                if (d < 0 || d >= bestD) continue;
                if (dx != 0 && dy != 0 && (!Walkable(c.x + dx, c.y) || !Walkable(c.x, c.y + dy))) continue;
                best = new Vector2Int(nx, ny); bestD = d;
            }
        Vector3 target = World(best.x, best.y);
        var door = doors[best.x, best.y];
        if (door != null && !door.IsOpen && door.key < 0 && (target - from).sqrMagnitude < 3.2f * 3.2f) door.Open();
        return target;
    }

    // Gunfire wakes enemies within earshot (measured along walkable paths).
    public void Noise()
    {
        foreach (var e in enemies)
        {
            if (e == null || e.Dead || e.Alert) continue;
            var c = CellOf(e.transform.position);
            if (InBounds(c) && dist[c.x, c.y] >= 0 && dist[c.x, c.y] <= 6) e.Hear();
        }
        foreach (var u in ufos)
            if (u != null && !u.Dead && player != null && Vector3.Distance(u.transform.position, player.transform.position) < 30) u.Wake();
    }

    private void Update()
    {
        if (player == null) return;
        var c = CellOf(player.transform.position);
        if (c != playerCell || dirty) { playerCell = c; dirty = false; Rebuild(); }

        // automap: reveal what's around the player
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int x = c.x + dx, y = c.y + dy;
                if (x < 0 || y < 0 || x >= Width || y >= Height || Seen[x, y]) continue;
                Seen[x, y] = true; SeenDirty = true;
            }

        // toxic floor
        if (!Completed && InBounds(c) && map[c.x, c.y] == '~' && player.transform.position.y < .5f && Time.time > nextAcid)
        {
            nextAcid = Time.time + .8f;
            player.TakeDamage(7, player.transform.position, Vector3.up, false);
        }
    }

    public char CharAt(int x, int y) => map[x, y];
    public Door DoorAt(int x, int y) => doors[x, y];

    // ---------------- completion ----------------
    public void Complete()
    {
        if (Completed) return;
        Completed = true;
        endTime = Time.time;
        RunState.totalTime += Elapsed;
        RunState.carried = player.Snapshot();
        player.Frozen = true;
        if (Hud.Instance != null) Hud.Instance.ShowIntermission();
    }

    public void LoadNext()
    {
        int next = SceneManager.GetActiveScene().buildIndex + 1;
        if (next < SceneManager.sceneCountInBuildSettings) SceneManager.LoadScene(next);
        else SceneManager.LoadScene("YouWin");
    }
}
