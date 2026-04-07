using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(DiagramHandler))]
public class DiagramEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DiagramHandler comp = (DiagramHandler)target;

        EditorGUILayout.Space(8);

        // Add a button
        if (GUILayout.Button("Color to ID"))
        {
            comp.changeNodesColor(true, false);
        }

        if (GUILayout.Button("Color to global Community"))
        {
            comp.changeNodesColor(false, false);
        }

        if (GUILayout.Button("Color to inner Community"))
        {
            comp.changeNodesColor(false, true);
        }

        if (GUILayout.Button("mat to phong"))
        {
            comp.changeNodesMat(0);
        }

        if (GUILayout.Button("mat to reflect"))
        {
            comp.changeNodesMat(1);
        }

        if (GUILayout.Button("mat to unlit"))
        {
            comp.changeNodesMat(2);
        }

        if (GUILayout.Button("node size same"))
        {
            comp.changeNodesSize(true);
        }
        if (GUILayout.Button("node size reset"))
        {
            comp.changeNodesSize(false);
        }

        if (GUILayout.Button("edge size same"))
        {
            comp.changeEdgesSize(true);
        }
        if (GUILayout.Button("edge size reset"))
        {
            comp.changeEdgesSize(false);
        }

        DrawDefaultInspector();
    }
}
