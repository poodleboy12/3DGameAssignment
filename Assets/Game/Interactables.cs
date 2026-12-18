using UnityEngine;

// Anything the player can press E on.
public abstract class Usable : MonoBehaviour
{
    public abstract string Prompt(PlayerController p);
    public abstract void Use(PlayerController p);
}

public class Door : Usable
{
    public int key = -1;              // -1 normal, 0 red, 1 yellow, 2 blue
    public Vector2Int cell;
    public bool IsOpen { get; private set; }
    private Vector3 closed;
    private float height;

    public void Init(int key, Vector2Int cell, float height)
    {
        this.key = key; this.cell = cell; this.height = height;
        closed = transform.position;
    }

    public override string Prompt(PlayerController p)
    {
        if (IsOpen) return null;
        if (key < 0) return "[E]  OPEN DOOR";
        return p.keys[key] ? "[E]  UNLOCK " + PlayerController.KeyNames[key] + " DOOR" : PlayerController.KeyNames[key] + " KEYCARD REQUIRED";
    }

    public override void Use(PlayerController p)
    {
        if (IsOpen) return;
        if (key >= 0 && !p.keys[key])
        {
            Sfx.Ui(Sound.Empty, .8f, .5f);
            if (Hud.Instance != null) Hud.Instance.Message("You need the " + PlayerController.KeyNames[key].ToLowerInvariant() + " keycard to open this door.");
            return;
        }
        Open();
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        Sfx.Play(Sound.Door, transform.position, 1);
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.MarkDirty();
    }

    private void Update()
    {
        if (IsOpen) transform.position = Vector3.MoveTowards(transform.position, closed + Vector3.up * (height - .15f), 3.2f * Time.deltaTime);
    }
}

public class SecretWall : Usable
{
    public Vector2Int cell;
    private bool open;
    private Vector3 closed;
    private float height;

    public void Init(Vector2Int cell, float height) { this.cell = cell; this.height = height; closed = transform.position; }

    public override string Prompt(PlayerController p) => null;   // secrets don't announce themselves

    public override void Use(PlayerController p)
    {
        if (open) return;
        open = true;
        Sfx.Play(Sound.Door, transform.position, 1, .8f);
        Sfx.Ui(Sound.Secret, .7f);
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.FoundSecret(cell);
    }

    private void Update()
    {
        if (!open) return;
        transform.position = Vector3.MoveTowards(transform.position, closed + Vector3.down * (height + .1f), 2.5f * Time.deltaTime);
        if (transform.position.y <= closed.y - height) gameObject.SetActive(false);
    }
}

public class ExitSwitch : Usable
{
    private bool used;
    public override string Prompt(PlayerController p) => used ? null : "[E]  EXIT LEVEL";

    public override void Use(PlayerController p)
    {
        if (used) return;
        used = true;
        Sfx.Ui(Sound.Switch, 1);
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r.gameObject != gameObject) r.sharedMaterial = Fx.Glow(new Color(.2f, 1f, .4f), 3);
        if (LevelBuilder.Instance != null) LevelBuilder.Instance.Complete();
    }
}

// Shoot it and stand back.
public class Barrel : MonoBehaviour, IDamageable
{
    private float hp = 20;
    private bool blown;

    public static void Spawn(Vector3 pos)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Barrel";
        go.transform.position = pos + Vector3.up * .65f;
        go.transform.localScale = new Vector3(.85f, .65f, .85f);
        go.GetComponent<Renderer>().sharedMaterial = Fx.Solid(new Color(.3f, .38f, .28f));
        var top = Fx.Shape(Fx.Sphere, go.transform.position, Vector3.one, Fx.Glow(new Color(.3f, 1f, .2f), 2.2f), go.transform);
        top.transform.localPosition = new Vector3(0, 1f, 0);
        top.transform.localScale = new Vector3(.8f, .08f, .8f);
        go.AddComponent<Barrel>();
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction, bool fromPlayer)
    {
        if (blown) return;
        hp -= amount;
        Fx.Puff(point, -direction);
        if (hp > 0) return;
        blown = true;
        Invoke(nameof(Blow), .12f);
    }

    private void Blow()
    {
        Vector3 p = transform.position;
        gameObject.SetActive(false);
        Fx.Explosion(p, 4.6f, 100, false);
        Destroy(gameObject);
    }
}

// Flickering ceiling lamp.
public class Flicker : MonoBehaviour
{
    private Light lamp;
    private float baseIntensity, next;
    private void Start() { lamp = GetComponent<Light>(); baseIntensity = lamp.intensity; }
    private void Update()
    {
        if (Time.time < next) return;
        next = Time.time + Random.Range(.04f, .25f);
        lamp.intensity = Random.value < .3f ? baseIntensity * .08f : baseIntensity * Random.Range(.7f, 1.1f);
    }
}
