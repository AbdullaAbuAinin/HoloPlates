#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CameraSettingsAction))]
public class CameraSettings : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(8);

            if (GUILayout.Button("StreamSettings", GUILayout.Height(28)))
            {
                var t = (CameraSettingsAction)target;

                // Makes the action undoable + marks scene dirty
                Undo.RecordObject(t.transform, "Edit Mode Action");
                Undo.RecordObject(t, "Edit Mode Action");

                t.streamSetting();

                EditorUtility.SetDirty(t);
                EditorUtility.SetDirty(t.transform);
            }

            if (GUILayout.Button("RecordingSettings", GUILayout.Height(28)))
            {
                var t = (CameraSettingsAction)target;

                // Makes the action undoable + marks scene dirty
                Undo.RecordObject(t.transform, "Edit Mode Action");
                Undo.RecordObject(t, "Edit Mode Action");

                t.recordSetting();

                EditorUtility.SetDirty(t);
                EditorUtility.SetDirty(t.transform);
            }

    }
}
#endif
