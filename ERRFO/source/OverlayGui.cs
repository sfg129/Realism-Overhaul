using UnityEngine;
namespace ERRFO;

internal static class OverlayGui
{
    // The public build strips GUIStyle(GUIStyle). Both branches retain the
    // parameterless native constructor; do not mutate the shared skin style.
    internal static GUIStyle LabelStyle() => new GUIStyle { font = GUI.skin.label.font };
}
