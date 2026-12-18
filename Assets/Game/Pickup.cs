using UnityEngine;

public enum PickupKind
{
    Stim, Medkit, ArmorShard, ArmorVest, HeavyArmor, Bullets, Clip, Shells, Rockets,
    Shotgun, Chaingun, Launcher, Rifle, Pistol, RedKey, YellowKey, BlueKey
}

// Walk over an item to take it. Items you can't use yet (full health, max ammo) stay on the floor.
public class Pickup : MonoBehaviour
{
    private PickupKind kind;
    private bool counts;
    private Vector3 home;
    private float phase;
    private int dropAmmo = -1;      // a gun the player threw: carries its loaded rounds
    private float readyAt;

    public static Pickup Drop(PickupKind kind, Vector3 pos, int rounds)
    {
        var p = Spawn(kind, pos, false);
        p.dropAmmo = rounds;
        p.readyAt = Time.time + 1.2f;
        return p;
    }

    public void TakeNow(PlayerController player)
    {
        if (!Give(player, out string message)) return;
        Sfx.Ui(Sound.WeaponPickup, .6f);
        if (Hud.Instance != null) Hud.Instance.Message(message);
        if (counts && LevelBuilder.Instance != null) LevelBuilder.Instance.Items++;
        Destroy(gameObject);
    }

    private bool IsWeapon => kind >= PickupKind.Shotgun && kind <= PickupKind.Pistol;
    private int WeaponIndex => System.Array.IndexOf(PlayerController.WeaponPickups, kind);

    public static Pickup Spawn(PickupKind kind, Vector3 pos, bool counts)
    {
        var go = new GameObject(kind.ToString());
        go.transform.position = pos;
        var p = go.AddComponent<Pickup>();
        p.kind = kind; p.counts = counts; p.home = pos; p.phase = pos.x * .37f + pos.z * .21f;
        p.BuildVisual();
        if (counts && LevelBuilder.Instance != null) LevelBuilder.Instance.TotalItems++;
        return p;
    }

    private GameObject Part(Mesh mesh, Vector3 local, Vector3 size, Material m)
    {
        var part = Fx.Shape(mesh, transform.position, size, m, transform);
        part.transform.localPosition = local;
        return part;
    }

    private void Gun(GameObject model, float length)
    {
        GameObject m;
        if (model != null) m = Instantiate(model, transform);
        else { m = Fx.LauncherModel(); m.transform.SetParent(transform, false); }
        foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
        m.transform.localPosition = Vector3.zero;
        var rs = m.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        var skin = model != null ? GameAssets.Get().WeaponSkin(model) : null;
        if (skin != null) foreach (var r in rs) { var ms = r.sharedMaterials; for (int k = 0; k < ms.Length; k++) ms[k] = skin; r.sharedMaterials = ms; }
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        float size = Mathf.Max(b.size.x, b.size.z);
        m.transform.localScale *= length / Mathf.Max(.01f, size);
        rs = m.GetComponentsInChildren<Renderer>();
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        m.transform.position += transform.position + Vector3.up * .35f - b.center;
    }

    private void BuildVisual()
    {
        var a = GameAssets.Get();
        var white = Fx.Solid(new Color(.9f, .9f, .88f));
        var red = Fx.Glow(new Color(.9f, .05f, .05f), 1.5f);
        var brass = Fx.Glow(new Color(.85f, .62f, .2f), .6f);
        switch (kind)
        {
            case PickupKind.Stim:
                Part(Fx.Cube, new Vector3(0, .15f, 0), new Vector3(.3f, .2f, .22f), white);
                Part(Fx.Cube, new Vector3(0, .26f, 0), new Vector3(.18f, .02f, .05f), red);
                Part(Fx.Cube, new Vector3(0, .26f, 0), new Vector3(.05f, .02f, .16f), red);
                break;
            case PickupKind.Medkit:
                Part(Fx.Cube, new Vector3(0, .2f, 0), new Vector3(.6f, .3f, .42f), white);
                Part(Fx.Cube, new Vector3(0, .36f, 0), new Vector3(.32f, .02f, .09f), red);
                Part(Fx.Cube, new Vector3(0, .36f, 0), new Vector3(.09f, .02f, .3f), red);
                break;
            case PickupKind.ArmorShard:
                Part(Fx.Cube, new Vector3(0, .3f, 0), Vector3.one * .22f, Fx.Textured("Armor", new Color(.3f, 1f, .4f), .6f)).transform.localRotation = Quaternion.Euler(45, 0, 45);
                break;
            case PickupKind.ArmorVest:
            case PickupKind.HeavyArmor:
                var vest = Fx.Textured("Armor", kind == PickupKind.ArmorVest ? new Color(.25f, .95f, .35f) : new Color(.3f, .55f, 1f), .5f);
                Part(Fx.Cube, new Vector3(0, .45f, 0), new Vector3(.62f, .62f, .2f), vest);
                Part(Fx.Cube, new Vector3(-.2f, .82f, 0), new Vector3(.16f, .2f, .2f), vest);
                Part(Fx.Cube, new Vector3(.2f, .82f, 0), new Vector3(.16f, .2f, .2f), vest);
                Fx.Lamp(transform, new Vector3(0, .8f, 0), kind == PickupKind.ArmorVest ? Color.green : new Color(.3f, .5f, 1f), 4, 2.5f);
                break;
            case PickupKind.Bullets:
                Part(Fx.Cube, new Vector3(0, .15f, 0), new Vector3(.45f, .25f, .28f), Fx.Solid(new Color(.35f, .4f, .25f)));
                Part(Fx.Cube, new Vector3(0, .3f, 0), new Vector3(.36f, .06f, .2f), brass);
                break;
            case PickupKind.Clip:
                Part(Fx.Cube, new Vector3(0, .1f, 0), new Vector3(.08f, .2f, .14f), brass);
                break;
            case PickupKind.Shells:
                Part(Fx.Cube, new Vector3(0, .13f, 0), new Vector3(.4f, .22f, .26f), Fx.Solid(new Color(.6f, .1f, .08f)));
                Part(Fx.Cube, new Vector3(0, .26f, 0), new Vector3(.32f, .04f, .18f), brass);
                break;
            case PickupKind.Rockets:
                for (int i = -1; i <= 1; i += 2)
                {
                    var r = Part(Fx.Cube, new Vector3(.1f * i, .35f, 0), new Vector3(.1f, .6f, .1f), Fx.Solid(new Color(.45f, .5f, .45f)));
                    Part(Fx.Cube, new Vector3(.1f * i, .7f, 0), new Vector3(.08f, .1f, .08f), red);
                }
                break;
            case PickupKind.Shotgun: Gun(a.shotgun, .9f); Fx.Lamp(transform, Vector3.up, new Color(1f, .8f, .5f), 4, 2); break;
            case PickupKind.Chaingun: Gun(a.chaingun, .8f); Fx.Lamp(transform, Vector3.up, new Color(1f, .8f, .5f), 4, 2); break;
            case PickupKind.Rifle: Gun(a.rifle, .9f); Fx.Lamp(transform, Vector3.up, new Color(1f, .8f, .5f), 4, 2); break;
            case PickupKind.Pistol: Gun(a.pistol, .45f); break;
            case PickupKind.Launcher: Gun(a.launcher, 1f); Fx.Lamp(transform, Vector3.up, new Color(1f, .8f, .5f), 4, 2); break;
            default:
                int k = kind - PickupKind.RedKey;
                var card = Part(Fx.Cube, new Vector3(0, .45f, 0), new Vector3(.36f, .24f, .03f), Fx.Glow(PlayerController.KeyColors[k], 3));
                Part(Fx.Cube, new Vector3(0, .02f, 0), new Vector3(.12f, .06f, .035f), white).transform.SetParent(card.transform, true);
                Fx.Lamp(transform, new Vector3(0, .6f, 0), PlayerController.KeyColors[k], 5, 3);
                break;
        }
    }

    private void Update()
    {
        float t = Time.time + phase;
        bool spin = kind >= PickupKind.Shotgun || kind == PickupKind.ArmorShard;
        transform.position = home + Vector3.up * (.06f * Mathf.Sin(t * 2.6f));
        if (spin) transform.rotation = Quaternion.Euler(0, t * 90, 0);
        var p = PlayerController.Instance;
        if (p == null || p.Dead) return;
        Vector3 d = p.transform.position - home;
        if (Mathf.Abs(d.y) > 1.6f || d.x * d.x + d.z * d.z > 1.3f * 1.3f || Time.time < readyAt) return;
        if (IsWeapon && !p.owned[WeaponIndex] && p.CarryCount >= PlayerController.CarryLimit) { p.OfferSwap(this); return; }
        if (!Give(p, out string message)) return;
        bool big = kind >= PickupKind.Shotgun || kind == PickupKind.HeavyArmor;
        Sfx.Ui(big ? Sound.WeaponPickup : Sound.Pickup, .6f);
        if (Hud.Instance != null) Hud.Instance.Message(message);
        if (counts && LevelBuilder.Instance != null) LevelBuilder.Instance.Items++;
        Destroy(gameObject);
    }

    private bool GiveGun(PlayerController p, int index, int ammoType, int amount) =>
        dropAmmo >= 0 ? p.GiveWeapon(index, ammoType, dropAmmo, false) : p.GiveWeapon(index, ammoType, amount);

    private bool Give(PlayerController p, out string msg)
    {
        switch (kind)
        {
            case PickupKind.Stim: msg = "Picked up a stimpack."; return p.GiveHealth(12, 100);
            case PickupKind.Medkit: msg = p.Health < 25 ? "Picked up a medkit that you REALLY need!" : "Picked up a medkit."; return p.GiveHealth(30, 100);
            case PickupKind.ArmorShard: msg = "Picked up an armor shard."; return p.GiveArmor(10, 1, false);
            case PickupKind.ArmorVest: msg = "Picked up the armor vest."; return p.GiveArmor(100, 1, true);
            case PickupKind.HeavyArmor: msg = "Picked up the HEAVY armor!"; return p.GiveArmor(200, 2, true);
            case PickupKind.Bullets: msg = "Picked up a box of bullets."; return p.GiveAmmo(0, 25);
            case PickupKind.Clip: msg = "Picked up a clip."; return p.GiveAmmo(0, 10);
            case PickupKind.Shells: msg = "Picked up some shotgun shells."; return p.GiveAmmo(1, 8);
            case PickupKind.Rockets: msg = "Picked up a pair of rockets."; return p.GiveAmmo(2, 3);
            case PickupKind.Pistol: msg = "Picked up the pistol."; return GiveGun(p, 0, 0, 12);
            case PickupKind.Shotgun: msg = "You got the shotgun!"; return GiveGun(p, 1, 1, 8);
            case PickupKind.Chaingun: msg = "You got the chaingun!"; return GiveGun(p, 2, 0, 40);
            case PickupKind.Rifle: msg = "You got the assault rifle!"; return GiveGun(p, 3, 0, 30);
            case PickupKind.Launcher: msg = "You got the rocket launcher!"; return GiveGun(p, 4, 2, 4);
            default:
                int k = kind - PickupKind.RedKey;
                if (k < 0) { msg = ""; return false; }
                msg = "Picked up the " + PlayerController.KeyNames[k].ToLowerInvariant() + " keycard.";
                return p.GiveKey(k);
        }
    }
}
