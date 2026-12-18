#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// The game spawns many lights and audio sources at runtime; their gizmo icons
// clutter the Game view when Gizmos are on. Turn those icons off automatically.
[InitializeOnLoad]
public static class HideGameViewIcons
{
    static HideGameViewIcons()
    {
        EditorApplication.delayCall += () =>
        {
            GizmoUtility.SetIconEnabled(typeof(Light), false);
            GizmoUtility.SetIconEnabled(typeof(AudioSource), false);
            GizmoUtility.SetIconEnabled(typeof(AudioListener), false);
            GizmoUtility.SetIconEnabled(typeof(Camera), false);
        };
    }
}
#endif
