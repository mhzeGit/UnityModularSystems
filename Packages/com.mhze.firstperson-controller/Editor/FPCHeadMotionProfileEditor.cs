using UnityEditor;
using UnityEngine;

namespace MHZE.FirstPersonController.Editor
{
    /// <summary>The Head Motion profile's inspector: a big choice of version on top, then everything else as usual.</summary>
    [CustomEditor(typeof(FPCHeadMotionProfile))]
    public sealed class FPCHeadMotionProfileEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var profile = (FPCHeadMotionProfile)target;
            SerializedProperty version = serializedObject.FindProperty(nameof(FPCHeadMotionProfile.version));
            if (profile.versions != null && profile.versions.Length > 0)
            {
                var names = new string[profile.versions.Length];
                for (int i = 0; i < names.Length; i++) names[i] = profile.versions[i].name;
                EditorGUILayout.LabelField("Version that plays (switch it while playing)", EditorStyles.boldLabel);
                version.intValue = GUILayout.SelectionGrid(Mathf.Clamp(version.intValue, 0, names.Length - 1), names, 1, GUILayout.Height(26f * names.Length));
                EditorGUILayout.Space();
            }
            DrawPropertiesExcluding(serializedObject, "m_Script", nameof(FPCHeadMotionProfile.version));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
