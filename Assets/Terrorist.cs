using System.Collections.Generic;
using UnityEngine;

public enum EnemyKind { Shambler, Hound, Gunner, Fiend, Brute }

// Ground enemy brain. The zombie prefab is reused for every type; each type
// gets its own size, colour, speed, attacks and toughness.
public class Terrorist : MonoBehaviour, IDamageable
{
    public float speed = 2.6f, followRadius = 15;          // legacy prefab fields
    public RuntimeAnimatorController deathController;

    private class Stats
    {
        public float hp, speed, scale = 1, meleeMin, meleeMax, meleeRange = 1.8f, meleeCooldown = 1.1f;
        public float rangedMin, rangedMax, rangedCooldown, windup = .5f, pain = .7f, keepDistance;
        public bool melee = true, ranged; public Projectile.Kind shot;
        public Color tint, eyes, blood = new Color(.45f, .02f, .02f);
        public float pitch = 1;
    }

    private static Stats For(EnemyKind k)
    {
        switch (k)
        {
            case EnemyKind.Hound:
                return new Stats { hp = 40, speed = 6.6f, scale = .95f, meleeMin = 12, meleeMax = 20, meleeCooldown = .75f, pain = .55f,
                    tint = new Color(1f, .42f, .4f), eyes = new Color(3f, .2f, .1f), pitch = 1.35f };
            case EnemyKind.Gunner:
                return new Stats { hp = 24, speed = 2.9f, melee = false, ranged = true, rangedMin = 5, rangedMax = 9, rangedCooldown = 2.1f,
                    windup = .55f, pain = .7f, keepDistance = 7, tint = new Color(.55f, .62f, .8f), eyes = new Color(.2f, 2f, 3f), pitch = 1.1f };
            case EnemyKind.Fiend:
                return new Stats { hp = 45, speed = 3.4f, meleeMin = 10, meleeMax = 16, ranged = true, shot = Projectile.Kind.Fireball,
                    rangedMin = 12, rangedMax = 20, rangedCooldown = 2f, windup = .5f, pain = .5f, keepDistance = 4,
                    tint = new Color(.95f, .62f, .32f), eyes = new Color(3f, 1.4f, .1f), pitch = .85f };
            case EnemyKind.Brute:
                return new Stats { hp = 260, speed = 2.7f, scale = 1.55f, meleeMin = 30, meleeMax = 45, meleeRange = 2.7f, meleeCooldown = 1.4f,
                    ranged = true, shot = Projectile.Kind.Plasma, rangedMin = 25, rangedMax = 35, rangedCooldown = 2.3f, windup = .7f, pain = .15f,
                    tint = new Color(.4f, .6f, .32f), eyes = new Color(2.5f, .2f, 2.5f), blood = new Color(.15f, .4f, .05f), pitch = .6f };
            default:
                return new Stats { hp = 12, speed = 2.5f, meleeMin = 8, meleeMax = 14, pain = .8f,
                    tint = new Color(.8f, .9f, .75f), eyes = new Color(1.2f, 1.5f, 1.3f) };
        }
    }

    private static readonly Dictionary<EnemyKind, Material> skins = new Dictionary<EnemyKind, Material>();

    public EnemyKind Kind { get; private set; }
    public bool Dead { get; private set; }
    public bool Alert { get; private set; }

    private Stats s;
    private float hp, moveSpeed;
    private CharacterController body;
    private Animator animator;
    private GameAssets assets;
    private Transform gunMuzzle;
    private Light cue;
    private float nextLook, nextMelee, nextRanged, stunUntil, attackEnd, strikeAt, strafeFlip, unstickUntil, stuckCheck;
    private int shotsLeft;
    private bool attacking, rangedAttack, seesPlayer, configured;
    private Vector3 lastPos, unstickDir;
    private float strafeSign = 1;

    public void Setup(EnemyKind kind)
    {
        configured = true;
        Kind = kind;
        s = For(kind);
        assets = GameAssets.Get();
        hp = s.hp * RunState.EnemyHealth;
        moveSpeed = s.speed * RunState.EnemySpeed * Random.Range(.92f, 1.08f);
        transform.localScale = Vector3.one * s.scale;

        var rb = GetComponent<Rigidbody>(); if (rb != null) Destroy(rb);
        foreach (var c in GetComponents<Collider>()) Destroy(c);
        body = gameObject.AddComponent<CharacterController>();
        body.height = 1.95f; body.radius = .42f; body.center = new Vector3(0, .98f, 0);
        body.stepOffset = .3f; body.skinWidth = .04f;

        animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        if (deathController == null) deathController = assets.death;

        if (!skins.TryGetValue(kind, out var skin) || skin == null)
        {
            skin = new Material(assets.zombieFinish != null ? assets.zombieFinish : Fx.Solid(Color.gray));
            skin.SetColor("_BaseColor", s.tint);
            skin.SetColor("_EmissionColor", s.eyes);
            skins[kind] = skin;
        }
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = skin;
            r.sharedMaterials = mats;
        }

        if (kind == EnemyKind.Gunner) AttachGun();
        cue = Fx.Lamp(transform, new Vector3(0, 1.5f, .6f), s.eyes.maxColorComponent > 0 ? s.eyes / s.eyes.maxColorComponent : Color.red, 5, 0);
        Play(assets.idle, 1);
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.Register(this);
    }

    private void AttachGun()
    {
        Transform hand = null;
        foreach (var t in GetComponentsInChildren<Transform>())
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("hand") && (n.Contains(".r") || n.Contains("_r") || n.Contains("right") || n.EndsWith(" r") || n.Contains("r_")) && !n.Contains("finger") && !n.Contains("thumb"))
            { hand = t; break; }
        }
        var gun = assets.chaingun != null ? Instantiate(assets.chaingun) : null;
        if (gun == null) return;
        foreach (var c in gun.GetComponentsInChildren<Collider>()) Destroy(c);
        gun.transform.position = Vector3.zero;
        var rs = gun.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.one);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        if (b.size.x > b.size.z * 1.2f) { gun.transform.rotation = Quaternion.Euler(0, -90, 0); b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); }
        float scale = .7f / Mathf.Max(.01f, b.size.z);
        var mount = new GameObject("gun mount").transform;
        mount.SetParent(hand != null ? hand : transform, false);
        if (hand == null) mount.localPosition = new Vector3(.28f, 1.15f, .35f);
        gun.transform.SetParent(mount, false);
        gun.transform.localScale *= scale / (hand != null ? hand.lossyScale.x : 1);
        gun.transform.localPosition = -b.center * scale / (hand != null ? hand.lossyScale.x : 1);
        // keep the gun pointing where the body faces, whatever the bone orientation is
        mount.rotation = transform.rotation;
        gunMount = mount;
        gunMuzzle = new GameObject("muzzle").transform;
        gunMuzzle.SetParent(mount, false);
        gunMuzzle.localPosition = new Vector3(0, .05f, .4f / Mathf.Max(.01f, mount.lossyScale.z));
    }

    private Transform gunMount;

    private void Start()
    {
        if (!configured) Setup(EnemyKind.Shambler);
    }

    private void LateUpdate()
    {
        if (gunMount != null && !Dead)
        {
            Vector3 look = transform.forward;
            var p = PlayerController.Instance;
            if (p != null && Alert) look = (p.transform.position + Vector3.up * 1.2f - gunMount.position).normalized;
            gunMount.rotation = Quaternion.LookRotation(look);
        }
    }

    private void Play(RuntimeAnimatorController c, float animSpeed)
    {
        if (animator == null || c == null) return;
        if (animator.runtimeAnimatorController != c) animator.runtimeAnimatorController = c;
        animator.speed = animSpeed;
    }

    private void Restart(RuntimeAnimatorController c, float animSpeed)
    {
        if (animator == null || c == null) return;
        if (animator.runtimeAnimatorController != c) animator.runtimeAnimatorController = c;   // a new controller starts its clip from the beginning
        else animator.Play(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, 0);
        animator.speed = animSpeed;
    }

    private Vector3 Eye => transform.position + Vector3.up * 1.55f * s.scale;

    private bool CanSee(PlayerController p, bool useFov)
    {
        Vector3 target = p.transform.position + Vector3.up * 1.5f;
        Vector3 d = target - Eye;
        if (d.sqrMagnitude > 45 * 45) return false;
        if (useFov && d.sqrMagnitude > 25 && Vector3.Angle(transform.forward, new Vector3(d.x, 0, d.z)) > 80) return false;
        return !Physics.Linecast(Eye, target, Layers.SolidMask, QueryTriggerInteraction.Ignore);
    }

    public void Wake()
    {
        if (Alert || Dead) return;
        Alert = true;
        nextRanged = Time.time + Random.Range(.6f, 1.6f) * s.rangedCooldown * .5f;
        Voice(Sound.Alert, .45f, s.pitch * Random.Range(.95f, 1.08f));
    }

    public void Hear() => Wake();

    public void TakeDamage(float amount, Vector3 point, Vector3 direction, bool fromPlayer)
    {
        if (Dead) return;
        hp -= amount;
        Fx.Blood(point, -direction, amount > 40 ? 10 : 4, s.blood);
        if (!Alert) Wake();
        if (hp <= 0) { Die(amount, direction); return; }
        if (Random.value < s.pain)
        {
            stunUntil = Time.time + .32f;
            attacking = false;
            if (cue != null) cue.intensity = 0;
            Restart(assets.hurt, 1.6f);
            Voice(Sound.Pain, .4f, s.pitch * Random.Range(.95f, 1.1f));
        }
    }

    private void Die(float amount, Vector3 direction)
    {
        Dead = true;
        attacking = false;
        if (cue != null) cue.intensity = 0;
        body.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        Restart(deathController, 1);
        Voice(Sound.Death, .5f, s.pitch * Random.Range(.8f, .9f));    // same voice, a bit lower
        if (amount > s.hp * .6f) Fx.Blood(transform.position + Vector3.up, direction, 16, s.blood);
        if (Kind == EnemyKind.Gunner) Pickup.Spawn(PickupKind.Clip, transform.position + transform.right * .5f, false);
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.OnKill();
        if (gunMount != null) gunMount.gameObject.SetActive(false);
    }

    private float nextGroan;

    // Zombie voice: uses the clips set in GameAssets (Optional zombie voice clips) when present,
    // otherwise the built-in generated groan.
    private void Voice(Sound kind, float volume, float pitch)
    {
        var a = GameAssets.Get();
        AudioClip custom = null;
        if (kind == Sound.Pain) custom = a.zombieHurt;
        else if (kind == Sound.Death) custom = a.zombieDeath != null ? a.zombieDeath : a.zombieHurt;
        if (custom == null && kind != Sound.Pain && a.zombieGroans != null && a.zombieGroans.Length > 0)
            custom = a.zombieGroans[Random.Range(0, a.zombieGroans.Length)];
        if (custom != null) Sfx.PlayClip(custom, transform.position, volume, pitch, 1);
        else Sfx.Play(kind, transform.position, volume, pitch);
    }

    private void Update()
    {
        if (Dead || !configured) return;
        var p = PlayerController.Instance;
        if (p == null) return;

        if (!Alert)
        {
            if (Time.time >= nextLook) { nextLook = Time.time + .25f; if (CanSee(p, true)) Wake(); }
            Play(assets.idle, 1);
            return;
        }
        if (p.Dead) { Play(assets.idle, 1); return; }
        if (Time.time >= nextGroan)
        {
            nextGroan = Time.time + Random.Range(3.5f, 8f);
            if (Kind != EnemyKind.Gunner) Voice(Sound.Groan, .32f, s.pitch * Random.Range(.92f, 1.08f));
        }
        if (Time.time < stunUntil) return;

        Vector3 to = p.transform.position - transform.position; to.y = 0;
        float dist = to.magnitude;
        if (Time.time >= nextLook) { nextLook = Time.time + .15f; seesPlayer = CanSee(p, false); }

        if (attacking) { Attack(p, to, dist); return; }

        if (s.melee && seesPlayer && dist < s.meleeRange && Time.time >= nextMelee)
        {
            attacking = true; rangedAttack = false;
            strikeAt = Time.time + .42f; attackEnd = Time.time + .85f;
            Restart(assets.attack, 1.4f);
            return;
        }
        if (s.ranged && seesPlayer && dist > 2.6f && dist < 40 && Time.time >= nextRanged)
        {
            if (Random.value < .75f)
            {
                attacking = true; rangedAttack = true;
                strikeAt = Time.time + s.windup; attackEnd = strikeAt + (Kind == EnemyKind.Gunner ? .45f : .4f);
                shotsLeft = Kind == EnemyKind.Gunner ? 3 : 1;
                Restart(Kind == EnemyKind.Gunner ? assets.idle : assets.attack, 1.2f);
                Sfx.Play(Sound.Pain, transform.position, .3f, s.pitch * 1.2f);
                return;
            }
            nextRanged = Time.time + .6f;
        }
        Chase(p, to, dist);
    }

    private void Face(Vector3 dir, float rate)
    {
        if (dir.sqrMagnitude < .001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), rate * Time.deltaTime);
    }

    private void Chase(PlayerController p, Vector3 to, float dist)
    {
        var level = LevelBuilder.Instance;
        Vector3 goal = p.transform.position;
        Vector3 dir;
        bool direct = seesPlayer && !Physics.SphereCast(transform.position + Vector3.up, body.radius * s.scale, to.normalized, out _, dist, Layers.SolidMask, QueryTriggerInteraction.Ignore);
        if (direct || level == null) dir = goal - transform.position;
        else dir = level.NextStep(transform.position) - transform.position;
        dir.y = 0;

        // ranged enemies hold their distance and strafe instead of walking into your face
        if (direct && s.keepDistance > 0 && dist < s.keepDistance)
        {
            if (Time.time > strafeFlip) { strafeFlip = Time.time + Random.Range(.8f, 1.8f); strafeSign = Random.value < .5f ? -1 : 1; }
            dir = Vector3.Cross(Vector3.up, to.normalized) * strafeSign;
        }
        else if (direct && dist < s.meleeRange * .8f) dir = Vector3.zero;

        // unstick when blocked by other enemies or corners
        if (Time.time > stuckCheck)
        {
            if ((transform.position - lastPos).sqrMagnitude < .15f && dir.sqrMagnitude > .01f)
            { unstickUntil = Time.time + .5f; unstickDir = Quaternion.Euler(0, Random.value < .5f ? 75 : -75, 0) * dir.normalized; }
            lastPos = transform.position; stuckCheck = Time.time + .6f;
        }
        if (Time.time < unstickUntil) dir = unstickDir;

        Vector3 move = dir.sqrMagnitude > .01f ? dir.normalized * moveSpeed : Vector3.zero;
        body.Move((move + Vector3.down * 4) * Time.deltaTime);
        Face(seesPlayer && dist < 10 ? to : (move.sqrMagnitude > .01f ? move : to), 420);
        Play(move.sqrMagnitude > .01f ? assets.walk : assets.idle, move.sqrMagnitude > .01f ? Mathf.Max(1, moveSpeed / 2.2f) : 1);
    }

    private void Attack(PlayerController p, Vector3 to, float dist)
    {
        Face(to, 600);
        body.Move(Vector3.down * 4 * Time.deltaTime);
        float warn = Mathf.Clamp01(1 - (strikeAt - Time.time) / Mathf.Max(.1f, s.windup));
        if (cue != null) cue.intensity = rangedAttack && Time.time < strikeAt ? warn * 6 : 0;

        if (Time.time >= strikeAt && (rangedAttack ? shotsLeft > 0 : strikeAt > 0))
        {
            if (!rangedAttack)
            {
                strikeAt = 0;
                nextMelee = Time.time + s.meleeCooldown * RunState.EnemyCooldown;
                if (dist < s.meleeRange + .7f && seesPlayer)
                {
                    p.TakeDamage(Random.Range(s.meleeMin, s.meleeMax) * RunState.EnemyDamage, p.transform.position + Vector3.up, to.normalized, false);
                    Sfx.Play(Sound.Melee, transform.position, .9f, Random.Range(.8f, 1f));
                }
            }
            else
            {
                shotsLeft--;
                Shoot(p);
                strikeAt = Time.time + .13f;
                if (shotsLeft == 0) nextRanged = Time.time + s.rangedCooldown * RunState.EnemyCooldown * Random.Range(.8f, 1.3f);
            }
        }
        if (Time.time >= attackEnd && (!rangedAttack || shotsLeft == 0))
        {
            attacking = false;
            if (cue != null) cue.intensity = 0;
        }
    }

    private void Shoot(PlayerController p)
    {
        Vector3 target = p.transform.position + Vector3.up * 1.2f;
        Vector3 from = gunMuzzle != null ? gunMuzzle.position : Eye + transform.forward * .5f * s.scale;
        if (Kind == EnemyKind.Gunner)
        {
            float dist = Vector3.Distance(from, target);
            float spread = 3.5f + dist * .15f;
            Vector3 dir = Quaternion.Euler(Random.Range(-spread, spread) * .5f, Random.Range(-spread, spread), 0) * (target - from).normalized;
            Vector3 end = from + dir * 60;
            if (Physics.Raycast(from, dir, out RaycastHit hit, 60, Layers.EnemyShotMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var victim = hit.collider.GetComponentInParent<PlayerController>();
                if (victim != null) victim.TakeDamage(Random.Range(s.rangedMin, s.rangedMax) * RunState.EnemyDamage, hit.point, dir, false);
                else
                {
                    var other = hit.collider.GetComponentInParent<IDamageable>();
                    if (other is Barrel) other.TakeDamage(10, hit.point, dir, false);
                    else Fx.Puff(hit.point, hit.normal);
                }
            }
            Fx.Tracer(from, end, new Color(1f, .8f, .4f));
            Fx.Flash(from, new Color(1f, .7f, .3f), 7, 6, .06f);
            Sfx.Play(Sound.GunnerShot, from, .9f, Random.Range(.95f, 1.08f));
            return;
        }
        // lead the target a little on harder skills
        if (RunState.skill >= Skill.Hard && p.TryGetComponent(out CharacterController pc))
            target += pc.velocity * Mathf.Min(.6f, Vector3.Distance(from, target) / 20f);
        float damage = Random.Range(s.rangedMin, s.rangedMax) * RunState.EnemyDamage;
        Projectile.Launch(s.shot, from, (target - from).normalized, gameObject, false, damage);
        if (Kind == EnemyKind.Brute && RunState.skill >= Skill.Hard)
            Projectile.Launch(s.shot, from, Quaternion.Euler(0, 7, 0) * (target - from).normalized, gameObject, false, damage);
    }
}
