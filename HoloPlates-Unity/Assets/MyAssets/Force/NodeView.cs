using MixedReality.Toolkit.SpatialManipulation;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.UI;

public sealed class NodeView : MonoBehaviour
{
    [Header("Data")]
    public string name;
    public string id;
    public int community;
    public int inner_community;
    public int degree;
    public string color;

    public bool selected = false;

    string[] d3SchemeCategory20Hex = new[]
    {
    "#2CA02C", "#aec7e8",
    "#ff7f0e", "#ffbb78",
    "#1f77b4", "#98df8a",
    "#9467bd", "#ff9896",
    "#9467bd", "#c5b0d5",
    "#8c564b", "#c49c94",
    "#e377c2", "#f7b6d2",
    "#7f7f7f", "#c7c7c7",
    "#bcbd22", "#dbdb8d",
    "#17becf", "#9edae5"
    };

    float value;
    Color matColor;
    public Material[] materials;

    public void ApplyDto(DiagramDtos.Node node, float value)
    {
        id = node.id;
        name = node.name;
        community = node.community;
        inner_community = node.inner_community;
        degree = node.degree;
        color = d3SchemeCategory20Hex[community];

        gameObject.name = node.name;
        this.value = value;

        var tmp = transform.GetChild(0).GetChild(0).GetComponent<TextMeshProUGUI>();
        tmp.text = $"ID: {node.id}\n\nName: {node.name}\nDegree: {node.degree}\nCommunity: {node.community}";

        Color newColor;
        ColorUtility.TryParseHtmlString(color, out matColor);

        var rayMarchingShape = GetComponent<RayMarchingShape>();
        var meshfilter = GetComponent<MeshFilter>();
        if (rayMarchingShape)
        {
            rayMarchingShape.setColor(matColor);
            rayMarchingShape.setSize(value);
            GetComponent<SphereCollider>().radius = value * 2;
        }

        else if (meshfilter) // none shader
        {
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i].color = matColor;
            }

            GetComponent<MeshRenderer>().material.color = matColor;

            Transform label = transform.GetChild(0);
            label.GetComponent<RadialView>().enabled = false;

            //nodeGo.GetComponent<NodeHandler>().setChild(child.gameObject);

            label.SetParent(null, true);
            float s = value * 2f;

            transform.localScale = new Vector3(s, s, s);

            label.SetParent(this.transform, true);
            RectTransform rectTransform = label.GetComponent<RectTransform>();
            rectTransform.anchoredPosition3D = new Vector3(0, 2f, 0);
            label.GetComponent<RadialView>().enabled = true;

        }

        else // 2d rawimage
        {

            var raw = GetComponent<RawImage>();
            if (raw) raw.color = matColor;
            transform.localScale = new Vector3(value, value, value);
        }

    }

    public void resetSize(bool same)
    {
        if (same)
            transform.localScale = new Vector3(0.015f, 0.015f, 0.015f);
        else
        {
            if (GetComponent<MeshFilter>())
                transform.localScale = new Vector3(value * 2, value * 2, value * 2);
            else // 2d rawimage
                transform.localScale = new Vector3(value, value, value);
        }

    }

    public void changeColortoID()
    {

        color = d3SchemeCategory20Hex[int.Parse(id) - 1];
        Color newColor;
        ColorUtility.TryParseHtmlString(color, out newColor);

        var rayMarchingShape = GetComponent<RayMarchingShape>();
        var meshfilter = GetComponent<MeshFilter>();
        if (rayMarchingShape)
        {
            rayMarchingShape.setColor(newColor);
        }

        else if (meshfilter) // none shader
        {
            GetComponent<MeshRenderer>().material.color = newColor;
        }

        else // 2d rawimage
        {
            var raw = GetComponent<RawImage>();
            if (raw) raw.color = newColor;
        }
    }

    public void changeColortoCommunity(bool inner)
    {
        if (inner)
            color = d3SchemeCategory20Hex[inner_community];
        else
            color = d3SchemeCategory20Hex[community];
        Color newColor;
        ColorUtility.TryParseHtmlString(color, out newColor);

        var rayMarchingShape = GetComponent<RayMarchingShape>();
        var meshfilter = GetComponent<MeshFilter>();
        if (rayMarchingShape)
        {
            rayMarchingShape.setColor(newColor);
        }

        else if (meshfilter) // none shader
        {
            GetComponent<MeshRenderer>().material.color = newColor;
        }

        else // 2d rawimage
        {
            var raw = GetComponent<RawImage>();
            if (raw) raw.color = newColor;
        }
    }

    public void changeMat(int nr)
    {
        GetComponent<MeshRenderer>().material = materials[nr];
        GetComponent<MeshRenderer>().material.color = matColor;
    }

    public void select(bool select)
    {
        Debug.Log($"select {name} : {select}");
        this.selected = select;

    }

}
