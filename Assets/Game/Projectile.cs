using UnityEngine;

// Visible, dodgeable projectiles: player rockets, fiend fireballs, brute plasma, UFO bolts.
public class Projectile : MonoBehaviour
{
    public enum Kind { Rocket, Fireball, Plasma, Bolt }

    private Kind kind;
    private Vector3 dir;
    private float speed, radius, damage, splash, splashRadius, born, nextSmoke;
    private GameObject owner;
    private bool fromPlayer;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    public static void Launch(Kind kind, Vector3 from, Vector3 dir, GameObject owner, bool fromPlayer, float damage)
    {
        var go = new GameObject(kind.ToString());
        go.layer = 2;
        go.transform.position = from;
        go.transform.rotation = Quaternion.LookRotation(dir);
        var p = go.AddComponent<Projectile>();
        p.kind = kind; p.dir = dir.normalized; p.owner = owner; p.fromPlayer = fromPlayer; p.damage = damage; p.born = Time.time;
        Color c;
        switch (kind)
        {
            case Kind.Rocket:
                p.speed = 26; p.radius = .15f; p.splash = 110; p.splashRadius = 4.2f; c = new Color(1f, .6f, .2f);
                var model = GameAssets.Get().rocket;
                if (model != null)
                {
                    var m = Instantiate(model, go.transform);
                    foreach (var col in m.GetComponentsInChildren<Collider>()) Destroy(col);
                    m.transform.localPosition = Vector3.zero;
                    m.transform.localRotation = Quaternion.Euler(90, 0, 0);
                    var rs = m.GetComponentsInChildren<Renderer>();
                    if (rs.Length > 0)
                    {
                        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                        float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                        m.transform.localScale *= .38f / Mathf.Max(.01f, size);
                    }
                }
                else Fx.Shape(Fx.Cube, from, new Vector3(.12f, .12f, .5f), Fx.Solid(Color.gray), go.transform).transform.localPosition = Vector3.zero;
                Fx.Shape(Fx.Sphere, from, Vector3.one * .18f, Fx.Glow(c, 6), go.transform).transform.localPosition = new Vector3(0, 0, -.3f);
                Sfx.Play(Sound.Rocket, from, .8f);
                break;
            case Kind.Plasma:
                p.speed = 17 * RunState.ProjectileSpeed; p.radius = .3f; c = new Color(.35f, 1f, .3f);
                Fx.Shape(Fx.Sphere, from, Vector3.one * .5f, Fx.Glow(c, 5), go.transform).transform.localPosition = Vector3.zero;
                Sfx.Play(Sound.Plasma, from, .8f, .8f);
                break;
            case Kind.Bolt:
                p.speed = 18 * RunState.ProjectileSpeed; p.radius = .25f; c = new Color(1f, .3f, .9f);
                Fx.Shape(Fx.Sphere, from, new Vector3(.3f, .3f, .7f), Fx.Glow(c, 5), go.transform).transform.localPosition = Vector3.zero;
                Sfx.Play(Sound.Plasma, from, .8f, 1.3f);
                break;
            default:
                p.speed = 15 * RunState.ProjectileSpeed; p.radius = .28f; c = new Color(1f, .45f, .1f);
                Fx.Shape(Fx.Sphere, from, Vector3.one * .42f, Fx.Glow(c, 5), go.transform).transform.localPosition = Vector3.zero;
                Sfx.Play(Sound.Fireball, from, .8f);
                break;
        }
        Fx.Lamp(go.transform, Vector3.zero, c, 6, 4);
    }

    private void Update()
    {
        float step = speed * Time.deltaTime;
        if (Time.time - born > 6) { Destroy(gameObject); return; }
        int n = Physics.SphereCastNonAlloc(transform.position, radius, dir, hits, step, Layers.EnemyShotMask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; int pick = -1;
        for (int i = 0; i < n; i++)
        {
            var h = hits[i];
            if (owner != null && h.collider.transform.IsChildOf(owner.transform)) continue;
            if (!fromPlayer && h.collider.GetComponentInParent<Terrorist>() != null) continue;   // monsters don't hit each other
            if (!fromPlayer && h.collider.GetComponentInParent<UFO>() != null) continue;
            float d = h.distance == 0 ? 0 : h.distance;
            if (d < best) { best = d; pick = i; }
        }
        if (pick >= 0) { Hit(hits[pick]); return; }
        transform.position += dir * step;

        if (kind == Kind.Rocket && Time.time > nextSmoke)
        {
            nextSmoke = Time.time + .03f;
            var puff = Fx.Shape(Fx.Cube, transform.position - dir * .4f, Vector3.one * .14f, Fx.Solid(new Color(.5f, .5f, .5f)));
            puff.AddComponent<Fader>().Init(.45f, 1, 2.2f, Random.insideUnitSphere * .4f + Vector3.up * .5f);
        }
    }

    private void Hit(RaycastHit h)
    {
        Vector3 point = h.distance == 0 ? transform.position : h.point;
        var target = h.collider.GetComponentInParent<IDamageable>();
        if (target != null) target.TakeDamage(damage, point, dir, fromPlayer);
        if (splash > 0) Fx.Explosion(point - dir * .25f, splashRadius, splash, fromPlayer);
        else
        {
            Fx.Flash(point - dir * .2f, kind == Kind.Plasma ? new Color(.35f, 1f, .3f) : kind == Kind.Bolt ? new Color(1f, .3f, .9f) : new Color(1f, .5f, .15f), 6, 8, .25f);
            Fx.Puff(point, -dir);
            Sfx.Play(Sound.Melee, point, .6f, 1.4f);
        }
        Destroy(gameObject);
    }
}
