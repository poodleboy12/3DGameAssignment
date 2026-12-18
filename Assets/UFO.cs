using UnityEngine;

// Flying enemy: a security attack drone (the class keeps its old UFO name so existing references still work).
// It builds its own model, hovers near the ceiling, strafes around the player, fires energy bolts
// and lobs grenades. When destroyed it sparks, spins down and explodes.
public class UFO : MonoBehaviour, IDamageable
{
    public GameObject bomb;            // optional custom grenade prefab; a built-in grenade is used when empty
    public float bombInterval = 5.5f;
    public bool Dead { get; private set; }
    public bool Alert { get; private set; }

    private float hp, hover, phase, nextShot, nextBomb, nextLook, fallSpeed, nextSpark, hurtUntil;
    private bool configured;
    private Light eyeLight;
    private Transform body, gun;
    private readonly Transform[] rotors = new Transform[4];
    private Renderer[] blinkers;
    private Vector3 lastPos;
    private AudioSource hum;

    public void Setup(float hoverHeight)
    {
        configured = true;
        hover = hoverHeight;
        hp = 110 * RunState.EnemyHealth;
        phase = Random.value * 10;
        BuildModel();
        var col = gameObject.AddComponent<SphereCollider>();
        col.radius = .85f;
        lastPos = transform.position;
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.Register(this);
    }

    private void Start() { if (!configured) Setup(transform.position.y); }

    private GameObject Part(Transform parent, Mesh mesh, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
    {
        var g = Fx.Shape(mesh, Vector3.zero, size, m, parent);
        g.layer = 0;
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(euler);
        return g;
    }

    private void BuildModel()
    {
        var hull = Fx.Solid(new Color(.2f, .22f, .25f));
        var plate = Fx.Textured("Panel", new Color(.75f, .78f, .8f), 0);
        var dark = Fx.Solid(new Color(.07f, .07f, .08f));
        var stripe = Fx.Textured("Hazard", Color.white, .2f);
        var eye = Fx.Glow(new Color(1f, .15f, .1f), 6);
        var blade = Fx.Solid(new Color(.12f, .12f, .13f));
        var guard = Fx.Solid(new Color(.3f, .3f, .32f));
        var cyl = Fx.Cylinder;

        body = new GameObject("Body").transform;
        body.SetParent(transform, false);
        Part(body, Fx.Sphere, Vector3.zero, new Vector3(1.1f, .5f, 1.1f), hull);                       // hull
        Part(body, Fx.Cube, new Vector3(0, .2f, 0), new Vector3(.75f, .14f, .75f), plate);             // armored top
        Part(body, cyl, new Vector3(0, -.05f, 0), new Vector3(1.15f, .04f, 1.15f), stripe);             // hazard band
        Part(body, Fx.Sphere, new Vector3(0, 0, .5f), new Vector3(.26f, .26f, .2f), eye);               // red eye
        Part(body, Fx.Cube, new Vector3(0, .09f, .46f), new Vector3(.34f, .06f, .16f), dark);           // brow plate
        gun = Part(body, Fx.Cube, new Vector3(0, -.3f, .15f), new Vector3(.12f, .12f, .55f), dark).transform;  // under-gun
        Part(body, Fx.Cube, new Vector3(0, -.22f, -.1f), new Vector3(.3f, .14f, .3f), plate);            // grenade pod

        blinkers = new Renderer[4];
        for (int i = 0; i < 4; i++)
        {
            float a = 45 + i * 90;
            Vector3 dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            Part(body, Fx.Cube, dir * .65f, new Vector3(.1f, .07f, .7f), hull, new Vector3(0, a, 0));    // arm
            Vector3 tip = dir * 1.05f;
            Part(body, cyl, tip + Vector3.up * .02f, new Vector3(.18f, .08f, .18f), dark);              // motor
            Part(body, cyl, tip + Vector3.up * .1f, new Vector3(.62f, .005f, .62f), guard);             // rotor guard
            rotors[i] = new GameObject("Rotor").transform;
            rotors[i].SetParent(body, false);
            rotors[i].localPosition = tip + Vector3.up * .13f;
            Part(rotors[i], Fx.Cube, Vector3.zero, new Vector3(.58f, .015f, .07f), blade);
            Part(rotors[i], Fx.Cube, Vector3.zero, new Vector3(.07f, .015f, .58f), blade);
            blinkers[i] = Part(body, Fx.Sphere, tip + Vector3.down * .08f, Vector3.one * .07f, Fx.Glow(i < 2 ? new Color(.2f, 1f, .3f) : new Color(1f, .2f, .15f), 4)).GetComponent<Renderer>();
        }
        eyeLight = Fx.Lamp(body, new Vector3(0, -.2f, .6f), new Color(1f, .25f, .15f), 7, 2.5f);

        hum = gameObject.AddComponent<AudioSource>();
        hum.clip = Sfx.Clip(Sound.DroneHum); hum.loop = true; hum.spatialBlend = 1; hum.dopplerLevel = 0;
        hum.rolloffMode = AudioRolloffMode.Linear; hum.minDistance = 2; hum.maxDistance = 26;
        hum.volume = .5f * Sfx.MasterVolume; hum.pitch = .85f;
        hum.time = Random.value * .9f;
        hum.Play();
    }

    public void Wake()
    {
        if (Alert || Dead) return;
        Alert = true;
        nextShot = Time.time + 1.2f;
        nextBomb = Time.time + 3f;
        Sfx.Play(Sound.DroneAlert, transform.position, .9f);
        if (hum != null) hum.pitch = 1.05f;
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction, bool fromPlayer)
    {
        if (Dead) return;
        hp -= amount;
        Wake();
        Fx.Puff(point, -direction);
        hurtUntil = Time.time + .15f;
        if (hp > 0) return;
        Dead = true;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (eyeLight != null) eyeLight.color = new Color(1f, .6f, .2f);
        Fx.Flash(transform.position, new Color(1f, .6f, .3f), 8, 6, .25f);
        Sfx.Play(Sound.DroneDeath, transform.position, 1);
        if (hum != null) hum.Stop();
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.OnKill();
    }

    private void Update()
    {
        if (!configured || body == null) return;
        float t = Time.time + phase;
        float spin = Dead ? 600 : 1500;
        foreach (var r in rotors) if (r != null) r.Rotate(0, spin * Time.deltaTime, 0);

        if (Dead)
        {
            // spin down trailing sparks, then explode on the floor
            fallSpeed += 11 * Time.deltaTime;
            transform.position += Vector3.down * fallSpeed * Time.deltaTime;
            body.Rotate(60 * Time.deltaTime, 280 * Time.deltaTime, 30 * Time.deltaTime);
            if (Time.time > nextSpark)
            {
                nextSpark = Time.time + .05f;
                Fx.Puff(transform.position, Random.onUnitSphere);
            }
            if (transform.position.y < .7f)
            {
                Fx.Explosion(transform.position, 4.5f, 60, true);
                Destroy(gameObject);
            }
            return;
        }

        bool blink = Mathf.Repeat(t, 1f) < .15f;
        foreach (var b in blinkers) if (b != null) b.enabled = blink || Time.time < hurtUntil;

        var p = PlayerController.Instance;
        if (p == null) return;
        if (!Alert)
        {
            transform.position += Vector3.up * Mathf.Sin(t * 1.3f) * .15f * Time.deltaTime;
            body.localRotation = Quaternion.Euler(0, t * 20, 0);
            if (Time.time > nextLook)
            {
                nextLook = Time.time + .3f;
                Vector3 eyeTarget = p.transform.position + Vector3.up * 1.5f;
                if ((eyeTarget - transform.position).sqrMagnitude < 35 * 35 && !Physics.Linecast(transform.position, eyeTarget, Layers.SolidMask)) Wake();
            }
            return;
        }
        if (p.Dead) return;

        // strafe in a loose circle around the player, keeping some distance
        Vector3 orbit = new Vector3(Mathf.Cos(t * .5f), 0, Mathf.Sin(t * .5f)) * 7;
        Vector3 goal = new Vector3(p.transform.position.x, hover + Mathf.Sin(t * 1.7f) * .35f, p.transform.position.z) + orbit;
        Vector3 step = Vector3.MoveTowards(transform.position, goal, 4.5f * RunState.EnemySpeed * Time.deltaTime);
        var level = LevelBuilder.Instance;
        if (level == null || level.IsOpen(step)) transform.position = step;

        // face the player and bank into the direction of travel
        Vector3 vel = (transform.position - lastPos) / Mathf.Max(Time.deltaTime, .0001f);
        lastPos = transform.position;
        Vector3 look = p.transform.position - transform.position; look.y = 0;
        if (look.sqrMagnitude > .01f)
        {
            Quaternion face = Quaternion.LookRotation(look);
            Vector3 localVel = Quaternion.Inverse(face) * vel;
            Quaternion tilt = Quaternion.Euler(Mathf.Clamp(localVel.z * 4, -18, 18), 0, Mathf.Clamp(-localVel.x * 4, -18, 18));
            body.rotation = Quaternion.Slerp(body.rotation, face * tilt, 6 * Time.deltaTime);
        }

        Vector3 target = p.transform.position + Vector3.up * 1.2f;
        Vector3 muzzle = gun.position + gun.forward * .3f;
        bool sees = !Physics.Linecast(muzzle, target, Layers.SolidMask);
        float flatDist = look.magnitude;

        if (sees && Time.time > nextShot)
        {
            nextShot = Time.time + 1.7f * RunState.EnemyCooldown * Random.Range(.8f, 1.3f);
            Fx.Flash(muzzle, new Color(1f, .3f, .2f), 5, 4, .08f);
            Sfx.Play(Sound.DroneZap, muzzle, .8f, Random.Range(.9f, 1.1f));
            Projectile.Launch(Projectile.Kind.Bolt, muzzle, (target - muzzle).normalized, gameObject, false, Random.Range(12f, 18f) * RunState.EnemyDamage);
        }
        if (sees && Time.time > nextBomb && flatDist > 3 && flatDist < 16)
        {
            nextBomb = Time.time + bombInterval * RunState.EnemyCooldown;
            ThrowGrenade(p.transform.position, flatDist);
        }
        if (eyeLight != null) eyeLight.intensity = 2.5f + Mathf.Sin(t * 8) * .8f;
    }

    // Lob a grenade in an arc that lands near the player.
    private void ThrowGrenade(Vector3 at, float dist)
    {
        Vector3 from = transform.position + Vector3.down * .45f;
        GameObject g;
        if (bomb != null) g = Instantiate(bomb, from, Quaternion.identity);
        else
        {
            g = new GameObject("Drone Grenade");
            g.transform.position = from;
            Fx.Shape(Fx.Sphere, from, Vector3.one * .3f, Fx.Solid(new Color(.15f, .2f, .12f)), g.transform).layer = 0;
            Fx.Shape(Fx.Sphere, from + Vector3.up * .12f, Vector3.one * .1f, Fx.Glow(new Color(1f, .2f, .1f), 5), g.transform).layer = 0;
            var sc = g.AddComponent<SphereCollider>(); sc.radius = .16f;
            var rbody = g.AddComponent<Rigidbody>(); rbody.mass = .5f;
            g.AddComponent<Bomb>().damage = 38;
        }
        foreach (var mine in GetComponentsInChildren<Collider>())
            foreach (var other in g.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(mine, other);
        var rb = g.GetComponent<Rigidbody>();
        if (rb != null)
        {
            // ballistic aim with a fixed flight time, a bit off target so it can be dodged
            float flight = Mathf.Lerp(.7f, 1.3f, dist / 16f);
            Vector3 aim = at + Random.insideUnitSphere * 1.2f; aim.y = 0;
            Vector3 v = (aim - from) / flight;
            v.y = (aim.y - from.y) / flight + .5f * -Physics.gravity.y * flight;
            rb.linearVelocity = v;
            rb.angularVelocity = Random.insideUnitSphere * 8;
        }
        Sfx.Play(Sound.Bomb, transform.position, .8f);
        Destroy(g, 6);
    }
}
