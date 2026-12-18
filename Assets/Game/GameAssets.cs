using UnityEngine;

// One place for every model, material and clip the game uses.
// Edit Assets/Resources/GameAssets.asset in the Inspector to swap art.
[CreateAssetMenu(menuName = "Game/Game Assets")]
public class GameAssets : ScriptableObject
{
    [Header("Characters")]
    public GameObject zombie;
    public GameObject ufo;
    public GameObject bomb;
    public GameObject rocket;
    public Material zombieFinish;

    [Header("Zombie animation controllers")]
    public RuntimeAnimatorController walk;
    public RuntimeAnimatorController attack;
    public RuntimeAnimatorController hurt;
    public RuntimeAnimatorController death;
    public RuntimeAnimatorController idle;

    [Header("Weapons (1 pistol, 2 shotgun, 3 chaingun, 4 rifle, 5 launcher)")]
    public GameObject pistol;
    public GameObject shotgun;
    public GameObject chaingun;
    public GameObject rifle;
    public GameObject launcher;   // leave empty to use the built-in tube launcher model
    public Material pistolFinish;
    [Tooltip("Colour textures of the gun models (pistol, shotgun, chaingun, rifle). The models' own imported materials are untextured.")]
    public Texture2D[] weaponSkins = new Texture2D[4];
    public Texture2D[] weaponNormals = new Texture2D[4];
    private Material[] weaponMats;

    // Textured URP material for one of the gun models (wood stocks, worn metal), or null if none.
    public Material WeaponSkin(GameObject model)
    {
        GameObject[] guns = { pistol, shotgun, chaingun, rifle };
        int i = System.Array.IndexOf(guns, model);
        if (i < 0 || weaponSkins == null || i >= weaponSkins.Length || weaponSkins[i] == null) return null;
        if (weaponMats == null) weaponMats = new Material[guns.Length];
        if (weaponMats[i] != null) return weaponMats[i];
        var m = new Material(Surface("Iron")) { name = guns[i].name + " Skin" };
        m.SetTexture("_BaseMap", weaponSkins[i]);
        m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureOffset("_BaseMap", Vector2.zero);   // the base surface is tiled; the gun skins are UV atlases
        m.SetTexture("_OcclusionMap", null); m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.DisableKeyword("_OCCLUSIONMAP");
        m.SetColor("_BaseColor", new Color(.9f, .88f, .86f));
        if (weaponNormals != null && i < weaponNormals.Length && weaponNormals[i] != null)
        {
            m.SetTexture("_BumpMap", weaponNormals[i]);
            m.SetFloat("_BumpScale", 1);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Metallic", .55f);
        m.SetFloat("_Smoothness", .32f);
        m.DisableKeyword("_EMISSION");
        return weaponMats[i] = m;
    }

    [Header("Level surfaces (looked up by name)")]
    public Material[] surfaces;

    [Header("Audio")]
    public AudioClip[] footsteps;
    public AudioClip music;

    [Header("Optional zombie voice clips (leave empty to use the built-in generated groan)")]
    public AudioClip[] zombieGroans;   // played when a zombie spots you and now and then while it chases you
    public AudioClip zombieHurt;       // played when a zombie is hit
    public AudioClip zombieDeath;      // played when a zombie dies

    private static GameAssets cached;
    public static GameAssets Get()
    {
        if (cached == null) cached = Resources.Load<GameAssets>("GameAssets");
        return cached;
    }

    public Material Surface(string name)
    {
        foreach (var m in surfaces) if (m != null && m.name == name) return m;
        return surfaces != null && surfaces.Length > 0 ? surfaces[0] : null;
    }
}
