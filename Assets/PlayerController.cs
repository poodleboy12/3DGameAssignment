using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// First-person player: fast movement, four weapons, health + armor, keycards.
public class PlayerController : MonoBehaviour, IDamageable
{
    public static PlayerController Instance { get; private set; }
    public AudioSource gunSound;   // kept so older scenes still load

    public static readonly int[] MaxAmmo = { 200, 50, 50 };
    public static readonly string[] AmmoNames = { "BULL", "SHEL", "RCKT" };
    public static readonly string[] KeyNames = { "RED", "YELLOW", "BLUE" };
    public static readonly Color[] KeyColors = { new Color(1f, .15f, .1f), new Color(1f, .85f, .1f), new Color(.2f, .45f, 1f) };

    public int Health { get; private set; } = 100;
    public int Armor { get; private set; }
    public int ArmorClass { get; private set; }
    public readonly int[] ammo = new int[3];
    public readonly bool[] owned = new bool[5];
    public readonly int[] mag = new int[5];                      // rounds loaded in each weapon
    public static readonly int[] MagSize = { 12, 8, 40, 30, 4 };
    public const int CarryLimit = 3;                             // guns you can hold at once: drop (G) or swap (E) to change
    public static readonly PickupKind[] WeaponPickups = { PickupKind.Pistol, PickupKind.Shotgun, PickupKind.Chaingun, PickupKind.Rifle, PickupKind.Launcher };
    public int CarryCount { get { int n = 0; foreach (bool o in owned) if (o) n++; return n; } }
    public Pickup SwapOffer;                                     // weapon on the floor we could swap for
    private float swapOfferTime;
    public bool Reloading => reloadWeapon >= 0;
    private int reloadWeapon = -1;
    private float reloadUntil;
    public readonly bool[] keys = new bool[3];
    public int Weapon { get; private set; }
    public bool Dead { get; private set; }
    public bool Frozen { get; set; }
    public float HurtTime { get; private set; } = -9;
    public float PickupTime { get; private set; } = -9;
    public float HitTime { get; private set; } = -9;
    public Usable LookingAt { get; private set; }
    public Camera View => view;

    private class WeaponDef
    {
        public string name; public int ammo, perShot = 1, pellets = 1;
        public float cooldown, spread, min, max, length, reload; public bool rocket;
        public Sound sound; public Vector3 offset;
        public Transform pivot, muzzle;
    }

    private WeaponDef[] weapons;
    private CharacterController body;
    private Camera view;
    private Transform head, holder;
    private Light torch, muzzleLight;
    private GameObject muzzleGlow;
    private float yaw, pitch, vy, nextFire, switchUntil, flashUntil, kick, shake, bobPhase, nextStep, lastHurtSound;
    private int pending = -1;
    private Vector3 horizontal;
    private const float Eye = 1.6f;

    public static PlayerController Spawn(Vector3 position, float yaw, Loadout loadout)
    {
        var go = new GameObject("Player");
        go.layer = Layers.Player;
        go.transform.position = position;
        var cc = go.AddComponent<CharacterController>();
        cc.height = 1.8f; cc.radius = .4f; cc.center = new Vector3(0, .9f, 0);
        cc.stepOffset = .45f; cc.skinWidth = .04f; cc.slopeLimit = 50;
        var p = go.AddComponent<PlayerController>();
        p.yaw = yaw;
        p.Load(loadout);
        return p;
    }

    private void Awake()
    {
        Instance = this;
        body = GetComponent<CharacterController>();
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        head = camGo.transform;
        head.SetParent(transform, false);
        head.localPosition = new Vector3(0, Eye, 0);
        view = camGo.AddComponent<Camera>();
        view.nearClipPlane = .04f; view.farClipPlane = 220; view.fieldOfView = 74;
        view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = Color.black;
        camGo.AddComponent<AudioListener>();

        holder = new GameObject("Weapons").transform;
        holder.SetParent(head, false);

        torch = new GameObject("Flashlight").AddComponent<Light>();
        torch.transform.SetParent(head, false);
        torch.transform.localPosition = new Vector3(0, .1f, .35f);   // above and ahead of the gun so the gun stays out of the beam
        torch.type = LightType.Spot; torch.range = 55; torch.spotAngle = 50; torch.innerSpotAngle = 20;
        torch.intensity = 11f; torch.color = new Color(1f, .93f, .82f);
        // real shadows so walls, crates and enemies block the beam, and a beam pattern (hotspot + soft ring)
        torch.shadows = LightShadows.Soft; torch.shadowStrength = .95f;
        torch.shadowBias = .04f; torch.shadowNormalBias = .4f; torch.shadowNearPlane = .2f;
        torch.cookie = FlashlightCookie();
        torch.enabled = false;

        muzzleLight = Fx.Lamp(holder, new Vector3(.2f, -.1f, .9f), new Color(1f, .7f, .3f), 9, 0);
        muzzleGlow = Fx.Shape(Fx.Cube, Vector3.zero, Vector3.one * .09f, Fx.Glow(new Color(1f, .75f, .3f), 8), holder);
        muzzleGlow.SetActive(false);
        BuildWeapons();
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    // ---------------- weapons ----------------
    private void BuildWeapons()
    {
        var a = GameAssets.Get();
        weapons = new[]
        {
            new WeaponDef { name = "PISTOL", ammo = 0, cooldown = .3f, reload = 1.1f, spread = .7f, min = 10, max = 16, length = .32f, sound = Sound.Pistol, offset = new Vector3(.2f, -.2f, .45f) },
            new WeaponDef { name = "SHOTGUN", ammo = 1, pellets = 8, cooldown = .9f, reload = 1.7f, spread = 5.5f, min = 7, max = 12, length = .85f, sound = Sound.Shotgun, offset = new Vector3(.2f, -.22f, .55f) },
            new WeaponDef { name = "CHAINGUN", ammo = 0, cooldown = .09f, reload = 1.9f, spread = 2.2f, min = 9, max = 14, length = .55f, sound = Sound.Chaingun, offset = new Vector3(.17f, -.2f, .5f) },
            new WeaponDef { name = "RIFLE", ammo = 0, cooldown = .14f, reload = 2f, spread = .8f, min = 16, max = 24, length = .8f, sound = Sound.Chaingun, offset = new Vector3(.18f, -.21f, .52f) },
            new WeaponDef { name = "LAUNCHER", ammo = 2, cooldown = .8f, reload = 2.1f, min = 70, max = 95, length = .72f, rocket = true, sound = Sound.Rocket, offset = new Vector3(.24f, -.25f, .55f) },
        };
        var models = new[] { a.pistol, a.shotgun, a.chaingun, a.rifle, a.launcher };
        for (int i = 0; i < weapons.Length; i++)
        {
            var w = weapons[i];
            w.pivot = new GameObject(w.name).transform;
            w.pivot.SetParent(holder, false);
            w.pivot.localPosition = w.offset;
            float halfLength = w.length / 2;
            if (models[i] != null || w.rocket)
            {
                var model = models[i] != null ? Instantiate(models[i]) : Fx.LauncherModel();
                model.transform.position = Vector3.zero;
                foreach (var c in model.GetComponentsInChildren<Collider>()) Destroy(c);
                var renderers = model.GetComponentsInChildren<Renderer>();
                var skin = a.WeaponSkin(models[i]);
                if (skin != null) foreach (var r in renderers) { var ms = r.sharedMaterials; for (int k = 0; k < ms.Length; k++) ms[k] = skin; r.sharedMaterials = ms; }
                else if (i == 0 && a.pistolFinish != null) foreach (var r in renderers) r.sharedMaterial = a.pistolFinish;
                Bounds b = WorldBounds(renderers);
                if (b.size.x > b.size.z * 1.2f)
                {
                    model.transform.rotation = Quaternion.Euler(0, -90, 0);
                    b = WorldBounds(renderers);
                }
                float scale = w.length / Mathf.Max(.01f, Mathf.Max(b.size.x, b.size.y, b.size.z));
                model.transform.SetParent(w.pivot, false);
                model.transform.localScale = model.transform.localScale * scale;
                model.transform.localPosition = -b.center * scale;
                foreach (var r in renderers)
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.gameObject.layer = 0;
                }
                halfLength = b.size.z * scale / 2;
            }
            else
            {
                Fx.Shape(Fx.Cube, Vector3.zero, new Vector3(.08f, .12f, w.length), Fx.Solid(new Color(.2f, .2f, .22f)), w.pivot).transform.localPosition = Vector3.zero;
            }
            w.muzzle = new GameObject("muzzle").transform;
            w.muzzle.SetParent(w.pivot, false);
            w.muzzle.localPosition = new Vector3(0, .03f, halfLength + .03f);
            w.pivot.gameObject.SetActive(false);
        }
    }

    // Beam pattern: bright centre hotspot, a softer spill ring and a gradual edge, with a little lens grain.
    private static Texture2D FlashlightCookie()
    {
        const int S = 128;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Flashlight Cookie" };
        var px = new Color[S * S];
        var rng = new System.Random(5);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x - S / 2f + .5f) / (S / 2f), dy = (y - S / 2f + .5f) / (S / 2f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float hotspot = Mathf.Exp(-r * r * 14f);
                float spill = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.35f, .98f, r)) * .42f;
                float ring = Mathf.Exp(-Mathf.Pow((r - .3f) / .05f, 2)) * .12f;
                float grain = 1 + ((float)rng.NextDouble() - .5f) * .06f;
                float v = Mathf.Clamp01((hotspot + spill + ring) * grain);
                px[y * S + x] = new Color(v, v, v, v);
            }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    private static Bounds WorldBounds(Renderer[] renderers)
    {
        if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one * .3f);
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    private void ShowWeapon(int i)
    {
        for (int k = 0; k < weapons.Length; k++) weapons[k].pivot.gameObject.SetActive(k == i);
    }

    public string WeaponName => weapons[Weapon].name;
    public int WeaponAmmoType => weapons[Weapon].ammo;

    private void Select(int i)
    {
        if (i < 0 || i >= weapons.Length || !owned[i] || (i == Weapon && pending < 0)) return;
        reloadWeapon = -1;
        pending = i;
        switchUntil = Time.time + .32f;
    }

    private bool HasAmmo(int i) => mag[i] > 0 || ammo[weapons[i].ammo] > 0;
    public int Reserve => ammo[weapons[Weapon].ammo];

    private void FillMag(int i)
    {
        int type = weapons[i].ammo;
        int n = Mathf.Min(MagSize[i] - mag[i], ammo[type]);
        mag[i] += n; ammo[type] -= n;
    }

    private void StartReload()
    {
        if (Reloading || mag[Weapon] >= MagSize[Weapon]) return;
        if (ammo[weapons[Weapon].ammo] == 0) { Sfx.Ui(Sound.Empty, .6f); return; }
        reloadWeapon = Weapon;
        reloadUntil = Time.time + weapons[Weapon].reload;
        Sfx.Ui(Sound.Switch, .5f, .6f);
    }

    private void SelectBest()
    {
        int[] order = { 3, 2, 1, 0, 4 };   // avoid auto-selecting the launcher (self damage)
        foreach (int i in order) if (owned[i] && HasAmmo(i) && i != Weapon) { Select(i); return; }
    }

    // ---------------- loadout ----------------
    public void Load(Loadout l)
    {
        Health = l.health; Armor = l.armor; ArmorClass = l.armorClass;
        for (int i = 0; i < 3; i++) ammo[i] = l.ammo[i];
        for (int i = 0; i < 5; i++) owned[i] = i < l.owned.Length && l.owned[i];
        pending = -1; reloadWeapon = -1;
        Weapon = owned[l.weapon] ? l.weapon : 0;
        if (!owned[Weapon]) for (int i = 0; i < 5; i++) if (owned[i]) { Weapon = i; break; }
        for (int i = 0; i < 5; i++) { mag[i] = 0; if (owned[i]) FillMag(i); }
        ShowWeapon(Weapon);
    }

    public Loadout Snapshot()
    {
        var l = new Loadout { health = Mathf.Max(1, Health), armor = Armor, armorClass = ArmorClass, weapon = Weapon };
        for (int i = 0; i < 3; i++) l.ammo[i] = ammo[i];
        l.owned = new bool[5];
        for (int i = 0; i < 5; i++) { l.owned[i] = owned[i]; l.ammo[weapons[i].ammo] += mag[i]; }
        for (int i = 0; i < 3; i++) l.ammo[i] = Mathf.Min(l.ammo[i], MaxAmmo[i]);
        return l;
    }

    // ---------------- pickups ----------------
    private bool Took() { PickupTime = Time.time; return true; }

    public bool GiveHealth(int amount, int max)
    {
        if (Health >= max) return false;
        Health = Mathf.Min(max, Health + amount);
        return Took();
    }

    public bool GiveArmor(int amount, int cls, bool setTo)
    {
        if (setTo)
        {
            if (Armor >= amount) return false;
            Armor = amount; ArmorClass = Mathf.Max(cls, 1);
            if (cls == 2) ArmorClass = 2;
            return Took();
        }
        if (Armor >= 200) return false;
        Armor = Mathf.Min(200, Armor + amount);
        if (ArmorClass == 0) ArmorClass = 1;
        return Took();
    }

    public bool GiveAmmo(int type, int amount)
    {
        if (ammo[type] >= MaxAmmo[type]) return false;
        bool wasEmpty = !HasAmmo(Weapon);
        ammo[type] = Mathf.Min(MaxAmmo[type], ammo[type] + Mathf.RoundToInt(amount * RunState.AmmoScale));
        if (wasEmpty) SelectBest();
        return Took();
    }

    public bool GiveWeapon(int index, int ammoType, int amount, bool scale = true)
    {
        bool fresh = !owned[index];
        if (fresh && CarryCount >= CarryLimit) return false;       // hands full: the pickup offers a swap instead
        bool gotAmmo = ammo[ammoType] < MaxAmmo[ammoType];
        if (!fresh && !gotAmmo) return false;
        owned[index] = true;
        ammo[ammoType] = Mathf.Min(MaxAmmo[ammoType], ammo[ammoType] + (scale ? Mathf.RoundToInt(amount * RunState.AmmoScale) : amount));
        if (fresh) { FillMag(index); Select(index); }
        return Took();
    }

    public void OfferSwap(Pickup p) { SwapOffer = p; swapOfferTime = Time.time; }
    public string WeaponTitle(int i) => weapons[i].name;

    // Throw the current gun on the floor in front of you. Its loaded rounds go with it.
    public void DropWeapon()
    {
        if (CarryCount <= 1 || Dead) return;
        int i = pending >= 0 ? pending : Weapon;
        Vector3 fwd = new Vector3(transform.forward.x, 0, transform.forward.z).normalized;
        float dist = Physics.Raycast(transform.position + Vector3.up, fwd, out var wall, 1.6f, Layers.SolidMask) ? Mathf.Max(.2f, wall.distance - .5f) : 1.4f;
        Vector3 at = transform.position + fwd * dist;
        at.y = Physics.Raycast(at + Vector3.up, Vector3.down, out var floor, 4f, Layers.SolidMask) ? floor.point.y : transform.position.y - body.height / 2;
        Pickup.Drop(WeaponPickups[i], at, mag[i]);
        owned[i] = false; mag[i] = 0; reloadWeapon = -1;
        Sfx.Ui(Sound.Switch, .6f, .7f);
        if (Hud.Instance != null) Hud.Instance.Message("Dropped the " + weapons[i].name.ToLowerInvariant() + ".");
        pending = -1;
        SelectBest();
        if (pending < 0) for (int k = 0; k < 5; k++) if (owned[k]) { Select(k); break; }
    }

    private void Swap(Pickup p)
    {
        DropWeapon();
        p.TakeNow(this);
    }

    public bool GiveKey(int k)
    {
        if (keys[k]) return false;
        keys[k] = true;
        return Took();
    }

    // ---------------- damage ----------------
    public void TakeDamage(float amount, Vector3 point, Vector3 direction, bool fromPlayer)
    {
        if (Dead || Frozen) return;
        int dmg = Mathf.RoundToInt(fromPlayer ? amount * .6f : amount);
        if (dmg <= 0) return;
        if (ArmorClass > 0 && Armor > 0)
        {
            int saved = ArmorClass == 2 ? dmg / 2 : dmg / 3;
            saved = Mathf.Min(saved, Armor);
            Armor -= saved; dmg -= saved;
            if (Armor == 0) ArmorClass = 0;
        }
        Health -= dmg;
        HurtTime = Time.time;
        Shake(Mathf.Clamp(dmg / 60f, .05f, .3f));
        if (Time.time > lastHurtSound + .25f) { lastHurtSound = Time.time; Sfx.Ui(Sound.PlayerHurt, .8f, Random.Range(.9f, 1.1f)); }
        if (Health <= 0) Die();
    }

    private void Die()
    {
        Health = 0; Dead = true;
        Sfx.Ui(Sound.PlayerDeath, 1);
        holder.gameObject.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        Invoke(nameof(GameOver), 2.8f);
    }

    private void GameOver() => SceneManager.LoadScene("GameOver");

    public void Shake(float amount) => shake = Mathf.Max(shake, amount);

    // ---------------- update ----------------
    private void Update()
    {
        if (Dead)
        {
            head.localPosition = Vector3.MoveTowards(head.localPosition, new Vector3(0, .35f, 0), 2.5f * Time.deltaTime);
            head.localRotation = Quaternion.RotateTowards(head.localRotation, Quaternion.Euler(pitch, 0, 35), 60 * Time.deltaTime);
            return;
        }
        if (Frozen || Time.timeScale == 0) return;
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;

        // look
        if (mouse != null)
        {
            Vector2 d = mouse.delta.ReadValue() * GameSettings.Sensitivity;
            yaw += d.x; pitch = Mathf.Clamp(pitch - d.y, -85, 85);
        }
        transform.rotation = Quaternion.Euler(0, yaw, 0);

        // move
        Vector2 input = Vector2.zero;
        if (keyboard != null)
        {
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1;
        }
        bool run = keyboard != null && keyboard.leftShiftKey.isPressed;
        float speed = run ? 11f : 7.5f;
        Vector3 wish = (transform.forward * input.y + transform.right * input.x);
        if (wish.sqrMagnitude > 1) wish.Normalize();
        horizontal = Vector3.MoveTowards(horizontal, wish * speed, 70 * Time.deltaTime);
        if (body.isGrounded) vy = keyboard != null && keyboard.spaceKey.wasPressedThisFrame ? 7.2f : -2f;
        else vy -= 20f * Time.deltaTime;
        body.Move((horizontal + Vector3.up * vy) * Time.deltaTime);

        // head bob + footsteps
        float moving = Mathf.Clamp01(new Vector3(body.velocity.x, 0, body.velocity.z).magnitude / 7.5f);
        bobPhase += Time.deltaTime * (run ? 11f : 8.5f) * moving;
        if (moving > .3f && Time.time > nextStep && body.isGrounded)
        {
            nextStep = Time.time + (run ? .28f : .38f);
            var steps = GameAssets.Get().footsteps;
            if (steps != null && steps.Length > 0) Sfx.PlayClip(steps[Random.Range(0, steps.Length)], transform.position, .3f, Random.Range(.9f, 1.1f), 0);
        }
        shake = Mathf.MoveTowards(shake, 0, Time.deltaTime * .8f);
        Vector3 shakeOffset = Random.insideUnitSphere * shake * .12f;
        head.localPosition = new Vector3(0, Eye + Mathf.Sin(bobPhase * 2) * .045f * moving, 0) + shakeOffset;
        kick = Mathf.MoveTowards(kick, 0, Time.deltaTime * 6);
        head.localRotation = Quaternion.Euler(pitch - kick * 1.8f, 0, 0);

        // weapon switching
        if (keyboard != null)
        {
            if (keyboard.digit1Key.wasPressedThisFrame) Select(0);
            if (keyboard.digit2Key.wasPressedThisFrame) Select(1);
            if (keyboard.digit3Key.wasPressedThisFrame) Select(2);
            if (keyboard.digit4Key.wasPressedThisFrame) Select(3);
            if (keyboard.digit5Key.wasPressedThisFrame) Select(4);
            if (keyboard.gKey.wasPressedThisFrame) DropWeapon();
            if (SwapOffer != null && Time.time - swapOfferTime > .2f) SwapOffer = null;
            if (keyboard.rKey.wasPressedThisFrame) StartReload();
            if (keyboard.fKey.wasPressedThisFrame) { torch.enabled = !torch.enabled; Sfx.Ui(Sound.Switch, .4f, 1.6f); }
            if (keyboard.eKey.wasPressedThisFrame)
            {
                if (LookingAt != null) LookingAt.Use(this);
                else if (SwapOffer != null) Swap(SwapOffer);
            }
        }
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .1f) Cycle(scroll > 0 ? -1 : 1);
        }
        float lower = 0;
        if (Reloading)
        {
            float k = 1 - (reloadUntil - Time.time) / weapons[reloadWeapon].reload;
            lower = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * .7f;
            if (Time.time >= reloadUntil) { FillMag(reloadWeapon); reloadWeapon = -1; Sfx.Ui(Sound.Switch, .5f, 1.1f); }
        }
        if (pending >= 0)
        {
            float t = (switchUntil - Time.time) / .32f;            // 1 -> 0
            if (t <= .5f && Weapon != pending) { Weapon = pending; ShowWeapon(Weapon); }
            lower = 1 - Mathf.Abs(t - .5f) * 2;
            if (t <= 0) pending = -1;
        }

        // gun sway
        var w = weapons[Weapon];
        Vector3 sway = new Vector3(Mathf.Cos(bobPhase) * .022f, -Mathf.Abs(Mathf.Sin(bobPhase)) * .018f, 0) * moving;
        w.pivot.localPosition = w.offset + sway + new Vector3(0, -.35f * lower, -.07f * kick);
        w.pivot.localRotation = Quaternion.Euler(-12 * kick, 0, 0);

        // muzzle flash
        bool flashing = Time.time < flashUntil;
        muzzleGlow.SetActive(flashing);
        muzzleLight.intensity = flashing ? 9 : 0;
        if (flashing)
        {
            muzzleLight.transform.position = w.muzzle.position;
            muzzleGlow.transform.position = w.muzzle.position;
            muzzleGlow.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(0, 90f));
        }

        // use target
        LookingAt = null;
        if (Physics.Raycast(head.position, head.forward, out RaycastHit useHit, 3.4f, Layers.ShotMask, QueryTriggerInteraction.Ignore))
            LookingAt = useHit.collider.GetComponentInParent<Usable>();

        // fire
        if (mouse != null && mouse.leftButton.isPressed && pending < 0 && !Reloading && Time.time >= nextFire) Fire();
    }

    private void Cycle(int dir)
    {
        int start = pending >= 0 ? pending : Weapon;
        for (int k = 1; k <= 5; k++)
        {
            int i = ((start + dir * k) % 5 + 5) % 5;
            if (owned[i]) { Select(i); return; }
        }
    }

    private void Fire()
    {
        var w = weapons[Weapon];
        if (mag[Weapon] <= 0)
        {
            nextFire = Time.time + .3f;
            if (ammo[w.ammo] > 0) { StartReload(); return; }
            Sfx.Ui(Sound.Empty, .6f);
            SelectBest();
            return;
        }
        mag[Weapon]--;
        if (mag[Weapon] == 0 && ammo[w.ammo] > 0) Invoke(nameof(StartReload), w.cooldown);
        nextFire = Time.time + w.cooldown;
        kick = 1;
        flashUntil = Time.time + .055f;
        Sfx.Ui(w.sound, .75f, Random.Range(.93f, 1.07f));
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.Noise();

        Ray aim = new Ray(head.position, head.forward);
        if (w.rocket)
        {
            Vector3 target = Physics.Raycast(aim, out RaycastHit rh, 200, Layers.ShotMask, QueryTriggerInteraction.Ignore) ? rh.point : aim.GetPoint(200);
            Vector3 from = w.muzzle.position;
            if (Physics.Linecast(head.position, from, Layers.SolidMask)) from = head.position + head.forward * .3f;
            Projectile.Launch(Projectile.Kind.Rocket, from, (target - from).normalized, gameObject, true, Random.Range(w.min, w.max));
            return;
        }
        for (int p = 0; p < w.pellets; p++)
        {
            Vector3 dir = head.rotation * Quaternion.Euler(Random.Range(-w.spread, w.spread) * .6f, Random.Range(-w.spread, w.spread), 0) * Vector3.forward;
            if (!Physics.Raycast(head.position, dir, out RaycastHit hit, 220, Layers.ShotMask, QueryTriggerInteraction.Ignore)) continue;
            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                target.TakeDamage(Random.Range(w.min, w.max), hit.point, dir, true);
                HitTime = Time.time;
            }
            else Fx.Puff(hit.point, hit.normal);
        }
    }
}

public static class GameSettings
{
    public static float Sensitivity = .11f;
}
