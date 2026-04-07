using System.Collections;
using System.Collections.Generic;
using MixedReality.Toolkit.SpatialManipulation;
using TMPro;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using MixedReality.Toolkit.Input;
using MixedReality.Toolkit;


public class NodeMaker : MonoBehaviour
{
    public GameObject node;
    public GameObject edge;
    public Canvas canvas;
    public float scale = 1000f;
    public float degreeScale = 2;

    public void createNode(NodeReciever.Node node, Color color)
    {
        float z = Random.Range(-50.0f, 50f);
        Vector3 pos = new Vector3((node.x - 600) / scale, (400 - node.y) / scale, z / scale);
        GameObject nodeGo = Instantiate(this.node, new Vector3(), Quaternion.identity, canvas.transform);
        nodeGo.GetComponent<NodeHandler>().setColor(color);
        nodeGo.GetComponent<MeshRenderer>().material.color = color;
        nodeGo.transform.localPosition = pos;

        Transform child = nodeGo.transform.GetChild(0);
        child.GetComponent<RadialView>().enabled = false;
        nodeGo.GetComponent<NodeHandler>().setChild(child.gameObject);

        child.SetParent(null, true);
        nodeGo.transform.localScale = new Vector3(node.degree * degreeScale, node.degree * degreeScale, node.degree * degreeScale);
        child.SetParent(nodeGo.transform, true);
        RectTransform rectTransform = child.GetComponent<RectTransform>();
        rectTransform.anchoredPosition3D = new Vector3(0, 1, -0.725f);
        child.GetComponent<RadialView>().enabled = true;


        nodeGo.name = node.id;
        GameObject text = nodeGo.transform.GetChild(0).transform.GetChild(0).gameObject;
        text
            .GetComponent<TextMeshProUGUI>().text =
            $"ID: {node.id}\n" +
            $"Degree: {node.degree.ToString("#.00")}\n" +
            $"Betweeness: {node.betweeness.ToString("#.00")}\n" +
            $"Community: {node.community}";

    }

    public void createEdge(Transform[] points)
    {

        GameObject edge = Instantiate(this.edge, new Vector3(), Quaternion.identity, canvas.transform);
        edge.GetComponent<LineController>().setupLine(points);
    }

}