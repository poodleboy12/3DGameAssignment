using System.Collections.Generic;
using UnityEngine;

public interface IDamageable
{
    void TakeDamage(float amount, Vector3 point, Vector3 direction, bool fromPlayer);
}

public static class Layers
{
    public const int Player = 8, Solid = 9;
    public const int SolidMask = 1 << Solid;
    public const int ShotMask = ~((1 << Player) | (1 << 2));     // everything but the player and Ignore Raycast
    public const int EnemyShotMask = ~(1 << 2);
}

// Visual effects built from primitives: no particle assets needed.
public static class Fx
{
    private static readonly Dictionary<int, Material> cache = new Dictionary<int, Material>();
    private static Mesh cube, sphere, cylinder;

    public static Mesh Cube { get { if (cube == null) cube = PrimitiveMesh(PrimitiveType.Cube); return cube; } }
    public static Mesh Sphere { get { if (sphere == null) sphere = PrimitiveMesh(PrimitiveType.Sphere); return sphere; } }
    public static Mesh Cylinder { get { if (cylinder == null) cylinder = PrimitiveMesh(PrimitiveType.Cylinder); return cylinder; } }

    private static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var go = GameObject.CreatePrimitive(type);
        var mesh = go.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(go);
        return mesh;
    }

    private static int Key(Color c, float glow) =>
        Mathf.RoundToInt(c.r * 255) | Mathf.RoundToInt(c.g * 255) << 8 | Mathf.RoundToInt(c.b * 255) << 16 | Mathf.RoundToInt(glow * 10) << 24;

    // Emissive material (cloned from the Amber surface, which has emission enabled).
    public static Material Glow(Color c, float intensity = 2.5f)
    {
        int key = Key(c, intensity + 1);
        if (cache.TryGetValue(key, out var m) && m != null) return m;
        var assets = GameAssets.Get();
        m = new Material(assets.Surface("Amber"));
        m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", c);
        m.SetColor("_EmissionColor", c * intensity);
        m.EnableKeyword("_EMISSION");
        cache[key] = m;
        return m;
    }

    // Built-in rocket launcher: olive tube with grips, sight and a rocket in the muzzle. Points along +Z, ~1 m long.
    public static GameObject LauncherModel()
    {
        var root = new GameObject("Launcher Model");
        var olive = Textured("Camo", Color.white, 0);
        var dark = Solid(new Color(.1f, .1f, .1f));
        var metal = Textured("BarMetal", new Color(.85f, .87f, .9f), 0);
        var stripe = Textured("Hazard", Color.white, .15f);
        var warhead = Glow(new Color(.9f, .15f, .1f), .6f);
        var lens = Glow(new Color(.2f, 1f, .4f), 2f);
        var cyl = Cylinder;
        GameObject P(Mesh m, Vector3 pos, Vector3 size, Material mat, Vector3 euler)
        {
            var g = Shape(m, Vector3.zero, size, mat, root.transform);
            g.transform.localPosition = pos; g.transform.localRotation = Quaternion.Euler(euler);
            return g;
        }
        Vector3 along = new Vector3(90, 0, 0);
        P(cyl, Vector3.zero, new Vector3(.13f, .5f, .13f), olive, along);                       // main tube (1 m)
        P(cyl, new Vector3(0, 0, .47f), new Vector3(.155f, .04f, .155f), metal, along);             // front ring
        P(cyl, new Vector3(0, 0, -.47f), new Vector3(.17f, .05f, .17f), dark, along);             // rear flare
        P(cyl, new Vector3(0, 0, .1f), new Vector3(.135f, .03f, .135f), stripe, along);           // hazard band
        P(Sphere, new Vector3(0, 0, .5f), new Vector3(.1f, .1f, .13f), warhead, Vector3.zero);  // rocket tip
        P(Cube, new Vector3(0, -.14f, -.05f), new Vector3(.05f, .14f, .07f), dark, new Vector3(15, 0, 0));   // grip
        P(Cube, new Vector3(0, -.12f, .2f), new Vector3(.045f, .12f, .06f), dark, Vector3.zero);             // front grip
        P(Cube, new Vector3(0, -.1f, .02f), new Vector3(.03f, .05f, .09f), metal, Vector3.zero);             // trigger guard
        P(Cube, new Vector3(.02f, .095f, .05f), new Vector3(.045f, .05f, .12f), dark, Vector3.zero);          // sight box (on top)
        P(Cube, new Vector3(.02f, .095f, .112f), new Vector3(.035f, .035f, .01f), lens, Vector3.zero);        // sight lens
        foreach (var c in root.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        return root;
    }

    // ---------- procedural textures for props ----------
    private static readonly Dictionary<string, Material> textured = new Dictionary<string, Material>();

    private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    public static Texture2D Tex(string name)
    {
        if (!textures.TryGetValue(name, out var t) || t == null) textures[name] = t = MakeTexture(name);
        return t;
    }

    public static Material Textured(string name, Color tint, float emission)
    {
        string key = name + tint + emission;
        if (textured.TryGetValue(key, out var m) && m != null) return m;
        var tex = Tex(name);
        m = new Material(GameAssets.Get().Surface("Amber"));
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", tint);
        m.SetTexture("_EmissionMap", tex);
        m.SetColor("_EmissionColor", tint * emission);
        if (emission > 0) m.EnableKeyword("_EMISSION"); else m.DisableKeyword("_EMISSION");
        textured[key] = m;
        return m;
    }

    private static Texture2D MakeTexture(string name)
    {
        const int S = 64;
        var rng = new System.Random(name.Length * 31 + name[0]);
        var px = new Color[S * S];
        Color yellow = new Color(.95f, .75f, .1f), black = new Color(.06f, .06f, .06f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float n = (float)rng.NextDouble() * .06f;
                Color c;
                switch (name)
                {
                    case "Camo":                                        // olive drab camouflage blotches
                    {
                        float v = Mathf.Sin(x * .19f + Mathf.Sin(y * .13f) * 2.2f) + Mathf.Sin(y * .23f + Mathf.Cos(x * .11f) * 2.6f);
                        c = v > .9f ? new Color(.16f, .19f, .1f) : v < -.7f ? new Color(.36f, .33f, .2f) : new Color(.27f, .32f, .17f);
                        c += new Color(n, n, n) * .5f;
                        break;
                    }
                    case "Screen":
                        c = new Color(.02f, .07f, .09f);
                        if (y > 34 && y % 6 < 2 && x > 6 && x < 12 + (y * 37 % 45)) c = new Color(.25f, 1f, .7f);
                        float wave = 16 + 9 * Mathf.Sin(x * .25f) * Mathf.Cos(x * .07f);
                        if (y < 30 && Mathf.Abs(y - wave) < 1.2f) c = new Color(1f, .7f, .2f);
                        if (y < 30 && y % 8 == 0) c += new Color(0, .08f, .08f);
                        if (x < 3 || x > S - 4 || y < 3 || y > S - 4) c = new Color(.35f, .38f, .4f);
                        break;
                    case "Panel":
                        c = new Color(.22f + n, .23f + n, .25f + n);
                        if (x % 32 == 0 || y % 32 == 0) c *= .55f;
                        if (y > 8 && y < 26 && x % 10 > 3 && x % 10 < 8 && x > 4 && x < 58)
                            c = (x / 10) % 3 == 0 ? new Color(.9f, .15f, .1f) : (x / 10) % 3 == 1 ? new Color(.2f, .9f, .3f) : new Color(1f, .7f, .1f);
                        if (y > 36 && y < 54 && x > 8 && x < 56) c = new Color(.08f, .09f, .1f) + new Color(0, n, n);
                        break;
                    case "Warning":
                        bool border = x < 8 || x > S - 9 || y < 8 || y > S - 9;
                        c = border ? (((x + y) / 6) % 2 == 0 ? yellow : black) : yellow;
                        if (!border && Mathf.Abs(x - 31.5f) < 3.5f && ((y > 26 && y < 52) || (y > 14 && y < 21))) c = black;
                        break;
                    case "Hazard":
                        c = ((x + y) / 8) % 2 == 0 ? yellow : black;
                        c *= 1 - n * 2;
                        break;
                    case "Pipe":
                        c = new Color(.36f + n, .38f + n, .4f + n) * (.75f + .25f * Mathf.Sin(x / (float)S * Mathf.PI));
                        if (y % 16 < 3) c = new Color(.6f, .45f, .15f);
                        break;
                    case "BarMetal":
                        float streak = (float)new System.Random(y * 131 + 7).NextDouble() * .05f;
                        c = new Color(.3f + n + streak, .285f + n + streak, .26f + n + streak);
                        if ((x * 7 + y * 3) % 61 == 0 || (x * 5 + y * 11) % 89 == 0) c *= .7f;       // scratches
                        if (Mathf.PerlinNoise(x * .09f, y * .09f) > .68f) c *= .85f;                   // grime
                        break;
                    default: // Armor
                        c = new Color(.75f + n, .78f + n, .75f + n);
                        if (y % 16 < 2 || Mathf.Abs(x - 31.5f) < 1) c *= .45f;
                        if (Mathf.Abs(x - 31.5f) + Mathf.Abs(y - 40) < 10 && Mathf.Abs(x - 31.5f) + Mathf.Abs(y - 40) > 6) c = Color.white;
                        if (x < 3 || x > S - 4) c *= .5f;
                        break;
                }
                px[y * S + x] = c;
            }
        var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    public static Material Solid(Color c)
    {
        int key = Key(c, 0);
        if (cache.TryGetValue(key, out var m) && m != null) return m;
        var assets = GameAssets.Get();
        m = new Material(assets.Surface("Iron"));
        m.SetTexture("_BaseMap", null);
        m.SetColor("_BaseColor", c);
        cache[key] = m;
        return m;
    }

    public static GameObject Shape(Mesh mesh, Vector3 pos, Vector3 scale, Material mat, Transform parent = null)
    {
        var go = new GameObject("fx");
        go.layer = 2;
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    public static Light Lamp(Transform parent, Vector3 localPos, Color c, float range, float intensity)
    {
        var go = new GameObject("light");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
        l.shadows = LightShadows.None;
        return l;
    }

    public static void Flash(Vector3 p, Color c, float range, float intensity, float life)
    {
        var go = new GameObject("flash");
        go.transform.position = p;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
        go.AddComponent<Fader>().Init(life, 1, 1);
    }

    private static void Debris(Vector3 p, Vector3 velocity, float size, Material m, float life, float gravity = 14)
    {
        var go = Shape(Cube, p, Vector3.one * size, m);
        go.transform.rotation = Random.rotation;
        go.AddComponent<Fader>().Init(life, 1, 0, velocity, gravity);
    }

    public static void Puff(Vector3 p, Vector3 normal)
    {
        var spark = Glow(new Color(1f, .8f, .4f), 3);
        var dust = Solid(new Color(.55f, .55f, .52f));
        for (int i = 0; i < 4; i++)
            Debris(p + normal * .05f, (normal + Random.insideUnitSphere * .8f) * Random.Range(2f, 5f), Random.Range(.04f, .08f), i < 2 ? spark : dust, .35f);
    }

    public static void Blood(Vector3 p, Vector3 dir, int count, Color color)
    {
        var m = Solid(color);
        for (int i = 0; i < count; i++)
            Debris(p, (dir * .6f + Random.insideUnitSphere + Vector3.up * .5f) * Random.Range(2f, 5.5f), Random.Range(.06f, .14f), m, Random.Range(.5f, 1f));
    }

    public static void Tracer(Vector3 a, Vector3 b, Color c)
    {
        var go = new GameObject("tracer");
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPosition(0, a); line.SetPosition(1, b);
        line.startWidth = .05f; line.endWidth = .02f;
        line.sharedMaterial = Glow(c, 4);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.AddComponent<Fader>().Init(.07f, 1, 1);
    }

    public static void Explosion(Vector3 p, float radius, float damage, bool fromPlayer)
    {
        // animated blast: white-hot core, rolling fireballs, shockwave ring, rising smoke, sparks, scorch mark
        var core = Shape(Sphere, p, Vector3.one * .4f, Glow(new Color(1f, .8f, .45f), 4));
        core.AddComponent<Fader>().Init(.18f, 1, radius * .9f / .4f);
        var fire = Glow(new Color(1f, .32f, .05f), 1.8f);
        var hot = Glow(new Color(1f, .6f, .15f), 2.4f);
        var smoke = Solid(new Color(.16f, .15f, .14f));
        var ash = Solid(new Color(.3f, .28f, .26f));
        for (int i = 0; i < 9; i++)
        {
            Vector3 off = Random.insideUnitSphere * radius * .35f; off.y = Mathf.Abs(off.y) * .6f;
            var ball = Shape(Sphere, p + off, Vector3.one, i % 3 == 0 ? hot : fire);
            ball.AddComponent<Billow>().Init(Random.Range(.45f, .75f), radius * Random.Range(.35f, .6f), off.normalized * 2.5f + Vector3.up * Random.Range(1.5f, 3.5f), Random.Range(0, .08f));
        }
        for (int i = 0; i < 7; i++)
        {
            Vector3 off = Random.insideUnitSphere * radius * .4f; off.y = Mathf.Abs(off.y) * .4f + .3f;
            var puff = Shape(Sphere, p + off, Vector3.one, i % 2 == 0 ? smoke : ash);
            puff.AddComponent<Billow>().Init(Random.Range(1.4f, 2.2f), radius * Random.Range(.4f, .65f), Vector3.up * Random.Range(1.2f, 2.4f) + off * .4f, Random.Range(.25f, .45f));
        }
        var ring = Shape(Cylinder, new Vector3(p.x, Mathf.Max(.05f, p.y - .25f), p.z), new Vector3(.5f, .01f, .5f), Glow(new Color(1f, .45f, .15f), 1.2f));
        ring.AddComponent<Fader>().Init(.22f, 1, radius * 2f / .5f);
        if (p.y < 1.5f)
        {
            var scorch = Shape(Cylinder, new Vector3(p.x, .015f, p.z), new Vector3(radius * .8f, .005f, radius * .8f), Solid(new Color(.05f, .045f, .04f)));
            Object.Destroy(scorch, 12);
        }
        for (int i = 0; i < 18; i++)
            Debris(p, (Random.insideUnitSphere + Vector3.up * .7f) * Random.Range(5f, 12f), Random.Range(.05f, .16f), i % 3 == 0 ? ash : hot, Random.Range(.4f, 1f));
        Flash(p + Vector3.up * .5f, new Color(1f, .6f, .25f), radius * 3.5f, 14, .45f);
        Sfx.Play(Sound.Explosion, p, 1f, Random.Range(.85f, 1.05f));
        if (PlayerController.Instance != null) PlayerController.Instance.Shake(Mathf.Clamp01(1.4f - Vector3.Distance(p, PlayerController.Instance.transform.position) / (radius * 4)) * .5f);

        var done = new HashSet<IDamageable>();
        foreach (var col in Physics.OverlapSphere(p, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            var target = col.GetComponentInParent<IDamageable>();
            if (target == null || !done.Add(target)) continue;
            Vector3 center = col.bounds.center;
            float dist = Vector3.Distance(p, col.ClosestPoint(p));
            if (Physics.Linecast(p + Vector3.up * .2f, center, Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
            float amount = damage * Mathf.Clamp01(1 - dist / radius);
            if (amount > 1) target.TakeDamage(amount, center, (center - p).normalized, fromPlayer);
        }
    }
}

// Grows quickly, drifts, then shrinks away: fireballs and smoke clouds.
public class Billow : MonoBehaviour
{
    private float life, born, size, delay;
    private Vector3 velocity;

    public void Init(float life, float size, Vector3 velocity, float delay)
    {
        this.life = life; this.size = size; this.velocity = velocity; this.delay = delay;
        born = Time.time;
        transform.localScale = Vector3.zero;
        transform.rotation = Random.rotation;
    }

    private void Update()
    {
        float k = (Time.time - born - delay) / life;
        if (k < 0) return;
        if (k >= 1) { Destroy(gameObject); return; }
        float grow = 1 - Mathf.Pow(1 - Mathf.Clamp01(k * 3.5f), 3);      // fast puff out
        float fade = 1 - Mathf.Pow(Mathf.Clamp01((k - .55f) / .45f), 2);  // shrink away at the end
        transform.localScale = Vector3.one * size * grow * fade;
        velocity *= 1 - 1.8f * Time.deltaTime;
        transform.position += velocity * Time.deltaTime;
        transform.Rotate(0, 40 * Time.deltaTime, 0);
    }
}

// Moves, scales and fades a short-lived effect, then destroys it.
public class Fader : MonoBehaviour
{
    private float life, born, startScale, endScale, gravity, startIntensity;
    private Vector3 velocity, baseScale;
    private Light lamp;

    public void Init(float life, float startScale, float endScale, Vector3 velocity = default, float gravity = 0)
    {
        this.life = life; this.startScale = startScale; this.endScale = endScale;
        this.velocity = velocity; this.gravity = gravity;
        born = Time.time;
        baseScale = transform.localScale;
        lamp = GetComponent<Light>();
        if (lamp != null) startIntensity = lamp.intensity;
    }

    private void Update()
    {
        float k = (Time.time - born) / life;
        if (k >= 1) { Destroy(gameObject); return; }
        if (velocity != Vector3.zero || gravity != 0)
        {
            velocity += Vector3.down * gravity * Time.deltaTime;
            Vector3 p = transform.position + velocity * Time.deltaTime;
            if (p.y < .03f) { p.y = .03f; velocity *= .4f; velocity.y = -velocity.y * .3f; }
            transform.position = p;
        }
        transform.localScale = baseScale * Mathf.Lerp(startScale, endScale, k);
        if (lamp != null) lamp.intensity = startIntensity * (1 - k);
    }
}

public enum Sound
{
    Pistol, Shotgun, Chaingun, Rocket, Explosion, Alert, Pain, Death, PlayerHurt, PlayerDeath,
    Pickup, WeaponPickup, Door, Fireball, Switch, Empty, Secret, GunnerShot, Plasma, Melee, Bomb,
    Groan, DroneHum, DroneAlert, DroneZap, DroneDeath, MenuMove, MenuPick
}

// Procedurally generated sound effects, so the game has audio without sound files.
public static class Sfx
{
    private const int Rate = 22050;
    private static AudioClip[] clips;
    private static AudioSource[] pool;
    private static int next;

    private static AudioClip Make(string name, float seconds, System.Func<float, float> f)
    {
        int n = Mathf.Max(1, (int)(seconds * Rate));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip Noise(string name, float len, float decay, float cutoff, float thumpHz, float thump, float gain)
    {
        var rng = new System.Random(name.Length * 7919 + (int)(len * 1000));
        float lp = 0, lp2 = 0;
        return Make(name, len, t =>
        {
            float w = (float)(rng.NextDouble() * 2 - 1);
            lp += cutoff * (w - lp);
            lp2 += cutoff * (lp - lp2);
            float body = thump * Mathf.Sin(2 * Mathf.PI * thumpHz * t * (1 - .3f * t / len)) * Mathf.Exp(-t * decay * .6f);
            return gain * Mathf.Min(1, t / .003f) * Mathf.Exp(-t * decay) * (lp2 * 2.2f + body);
        });
    }

    // shape: 0 sine, 1 saw, 2 square
    private static AudioClip Sweep(string name, float len, float f0, float f1, int shape, float noise, float growl, float gain)
    {
        var rng = new System.Random(name.Length * 104729);
        float phase = 0, lp = 0;
        return Make(name, len, t =>
        {
            float k = t / len;
            float f = Mathf.Lerp(f0, f1, k) * (1 + growl * Mathf.Sin(2 * Mathf.PI * 31 * t));
            phase += f / Rate;
            float p = phase - Mathf.Floor(phase);
            float wave = shape == 0 ? Mathf.Sin(2 * Mathf.PI * p) : shape == 1 ? 2 * p - 1 : (p < .5f ? .8f : -.8f);
            lp += .25f * ((float)(rng.NextDouble() * 2 - 1) - lp);
            float env = Mathf.Min(1, t / .015f) * Mathf.Pow(1 - k, 1.4f);
            return gain * env * (wave + noise * lp * 3);
        });
    }

    // Throat-like voice: a buzzy pitch source pushed through two resonant "formant" filters,
    // with breath noise, wobble and a gurgle. Used for zombie groans, pain grunts and death moans.
    private static AudioClip Voice(string name, float len, float f0, float f1, float formA0, float formA1, float formB0, float formB1, float gurgle, float breath, float gain, float attack = .05f)
    {
        var rng = new System.Random(name.GetHashCode());
        int n = (int)(len * Rate);
        var data = new float[n];
        float phase = 0, jitter = 0, aLow = 0, aBand = 0, bLow = 0, bBand = 0, peak = .0001f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, k = t / len;
            jitter += .002f * ((float)(rng.NextDouble() * 2 - 1) - jitter * .02f);
            float pitch = Mathf.Lerp(f0, f1, Mathf.SmoothStep(0, 1, k)) * (1 + .035f * Mathf.Sin(2 * Mathf.PI * 5.3f * t) + jitter * 4);
            phase += pitch / Rate; phase -= Mathf.Floor(phase);
            float src = (2 * phase - 1) * .8f + (float)(rng.NextDouble() * 2 - 1) * breath;
            src *= 1 + gurgle * Mathf.Sin(2 * Mathf.PI * (24 + 9 * Mathf.Sin(t * 3)) * t);
            // two state-variable band-pass filters
            float fa = 2 * Mathf.Sin(Mathf.PI * Mathf.Lerp(formA0, formA1, k) / Rate), fb = 2 * Mathf.Sin(Mathf.PI * Mathf.Lerp(formB0, formB1, k) / Rate);
            aLow += fa * aBand; float aHigh = src - aLow - .22f * aBand; aBand += fa * aHigh;
            bLow += fb * bBand; float bHigh = src - bLow - .28f * bBand; bBand += fb * bHigh;
            float env = Mathf.Min(1, t / attack) * Mathf.Pow(1 - k, 1.2f);
            float v = (aBand + .55f * bBand + .15f * src) * env;
            data[i] = v; peak = Mathf.Max(peak, Mathf.Abs(v));
        }
        for (int i = 0; i < n; i++) data[i] = data[i] / peak * gain;
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Rotor buzz for the drone: a seamless loop (whole cycles only).
    private static AudioClip Hum(string name)
    {
        const float len = 1f;
        var rng = new System.Random(77);
        float lp = 0;
        return Make(name, len, t =>
        {
            float blade = .55f + .45f * Mathf.Sin(2 * Mathf.PI * 46 * t);
            float buzz = Mathf.Sin(2 * Mathf.PI * 110 * t) * .5f + Mathf.Sin(2 * Mathf.PI * 220 * t) * .3f + Mathf.Sin(2 * Mathf.PI * 331 * t) * .15f;
            lp += .08f * ((float)(rng.NextDouble() * 2 - 1) - lp);
            return .5f * blade * (buzz + lp * 2.5f);
        });
    }

    private static void Build()
    {
        clips = new AudioClip[System.Enum.GetValues(typeof(Sound)).Length];
        clips[(int)Sound.Pistol] = Noise("pistol", .3f, 16, .5f, 120, .9f, .9f);
        clips[(int)Sound.Shotgun] = Noise("shotgun", .75f, 6.5f, .3f, 62, 1.3f, 1f);
        clips[(int)Sound.Chaingun] = Noise("chaingun", .17f, 28, .55f, 130, .7f, .8f);
        clips[(int)Sound.Rocket] = Noise("rocket", .7f, 4, .14f, 48, .6f, .8f);
        clips[(int)Sound.Explosion] = Noise("explosion", 1.5f, 2.8f, .06f, 38, 1.5f, 1.3f);
        // zombie voice: one short, low, hollow "hrrrmm" groan, reused for spotting you, groaning, getting hit and dying
        clips[(int)Sound.Groan] = Voice("groan", .8f, 90, 74, 420, 380, 760, 690, .3f, .15f, .6f, .06f);
        clips[(int)Sound.Alert] = clips[(int)Sound.Groan];
        clips[(int)Sound.Death] = clips[(int)Sound.Groan];
        clips[(int)Sound.Pain] = Voice("pain", .38f, 98, 84, 450, 410, 800, 740, .25f, .15f, .55f, .02f);              // shorter "hrm"
        clips[(int)Sound.PlayerHurt] = Voice("hurt", .28f, 190, 150, 700, 620, 1250, 1150, .05f, .15f, .45f, .01f);
        clips[(int)Sound.PlayerDeath] = Voice("pdeath", 1.3f, 200, 70, 750, 450, 1300, 900, .25f, .2f, .55f, .02f);
        clips[(int)Sound.DroneHum] = Hum("dronehum");
        clips[(int)Sound.DroneAlert] = Make("dronealert", .5f, t => (t % .25f < .12f ? .3f * Mathf.Sign(Mathf.Sin(2 * Mathf.PI * (t < .25f ? 1250 : 1650) * t)) : 0) * Mathf.Min(1, (t % .25f) / .005f));
        clips[(int)Sound.DroneZap] = Sweep("dronezap", .22f, 1900, 350, 1, .15f, 0, .35f);
        clips[(int)Sound.DroneDeath] = Sweep("dronedeath", 1.4f, 900, 60, 1, .6f, .2f, .5f);
        clips[(int)Sound.MenuMove] = Sweep("menumove", .07f, 700, 500, 2, 0, 0, .25f);
        clips[(int)Sound.MenuPick] = Noise("menupick", .35f, 9, .4f, 90, 1, .8f);
        clips[(int)Sound.Pickup] = Sweep("pickup", .12f, 900, 1450, 0, 0, 0, .4f);
        clips[(int)Sound.WeaponPickup] = Sweep("weapon", .4f, 420, 900, 2, 0, 0, .3f);
        clips[(int)Sound.Door] = Noise("door", 1.1f, 1.8f, .035f, 52, .9f, .9f);
        clips[(int)Sound.Fireball] = Noise("fireball", .55f, 4.5f, .12f, 0, 0, .8f);
        clips[(int)Sound.Switch] = Sweep("switch", .12f, 1300, 600, 2, 0, 0, .35f);
        clips[(int)Sound.Empty] = Sweep("empty", .06f, 2100, 1800, 2, 0, 0, .2f);
        clips[(int)Sound.Secret] = Sweep("secret", .7f, 330, 700, 0, 0, .02f, .45f);
        clips[(int)Sound.GunnerShot] = Noise("gunner", .3f, 15, .45f, 95, .8f, .8f);
        clips[(int)Sound.Plasma] = Sweep("plasma", .45f, 950, 280, 0, .3f, .1f, .45f);
        clips[(int)Sound.Melee] = Noise("melee", .22f, 18, .2f, 85, 1, .8f);
        clips[(int)Sound.Bomb] = Sweep("bomb", .9f, 1400, 500, 0, .1f, 0, .3f);
    }

    private static AudioSource Source()
    {
        if (pool == null || pool[0] == null)
        {
            var root = new GameObject("Sfx Pool");
            pool = new AudioSource[28];
            for (int i = 0; i < pool.Length; i++)
            {
                var go = new GameObject("voice");
                go.transform.SetParent(root.transform);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.dopplerLevel = 0;
                s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 4; s.maxDistance = 55;
                pool[i] = s;
            }
        }
        next = (next + 1) % pool.Length;
        return pool[next];
    }

    public static AudioClip Clip(Sound s) { if (clips == null || clips[0] == null) Build(); return clips[(int)s]; }

    public static void Play(Sound s, Vector3 pos, float volume = 1, float pitch = 1) => PlayClip(Clip(s), pos, volume, pitch, 1);
    public static void Ui(Sound s, float volume = 1, float pitch = 1) => PlayClip(Clip(s), Vector3.zero, volume, pitch, 0);

    public static float MasterVolume = .45f;   // placeholder sounds were too loud; raise or lower this to taste

    public static void PlayClip(AudioClip clip, Vector3 pos, float volume, float pitch, float spatial)
    {
        if (clip == null) return;
        var src = Source();
        src.transform.position = pos;
        src.spatialBlend = spatial;
        src.pitch = pitch;
        src.volume = volume * MasterVolume;
        src.clip = clip;
        src.Play();
    }
}
