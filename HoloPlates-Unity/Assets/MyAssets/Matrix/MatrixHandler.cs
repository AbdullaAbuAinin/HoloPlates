using MixedReality.Toolkit.UX;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;


public class MatrixHandler : MonoBehaviour
{
    public GameObject LabelY; // text
    public GameObject LabelX;
    public GameObject element;

    DiagramDtos.ForceDiagramSource diagram;

    public float maxDepth;

    GameObject[,] children = new GameObject[0, 0];

    public Vector2 margin = new Vector2(4.2f, 4.2f);

    public PressableButton button;
    private Dictionary<string, int> _labelToIndex;

    public void setDiagram(DiagramDtos.ForceDiagramSource diagram)
    {
        this.diagram = diagram;
        _labelToIndex = diagram.nodes
            .Select((n, idx) => (n.name, idx))
            .ToDictionary(x => x.name, x => x.idx);
    }

    public void generateMatrix()
    {

        // reset
#if UNITY_EDITOR
        foreach (Transform child in transform)
        {
            DestroyImmediate(child.gameObject);
        }
#else
        foreach (Transform child in transform)
            {
                Destroy(child.gameObject);
            }
#endif
        children = new GameObject[diagram.nodes.Count, diagram.nodes.Count];

        for (int i = 0; i < diagram.nodes.Count; i++)
        {
            DiagramDtos.Node node = diagram.nodes[i];
            //TextMeshProUGUI labelGoX = Instantiate(Label, this.transform);
            //labelGoX.rectTransform.anchoredPosition = new Vector2((i + 1) * margin.x, i* 1.2f);
            //labelGoX.rectTransform.rotation = Quaternion.Euler(0f, 180f, -20f);
            //labelGoX.SetText(node.name.Split(' ')[0]);

            GameObject labelGoX = Instantiate(LabelX, this.transform);
            labelGoX.transform.GetComponent<RectTransform>().anchoredPosition = new Vector2((i) * margin.x + (margin.x / 2), 2f);
            labelGoX.transform.GetComponent<RectTransform>().sizeDelta = new Vector2(7, i * 1.2f);
            labelGoX.transform.GetChild(0).GetComponent<RectTransform>().rotation = Quaternion.Euler(0f, 180f, -20f);
            labelGoX.transform.GetChild(0).GetComponent<TextMeshProUGUI>().SetText(node.name.Split(' ')[0]);

            for (int j = 0; j < diagram.nodes.Count; j++)
            {

                GameObject elementGo = Instantiate(element, this.transform);

                elementGo.GetComponent<RectTransform>().anchoredPosition = new Vector2((j) * margin.x + (margin.x/2), (i + 1) * margin.y - (margin.y / 2));

                children[i, j] = elementGo;
            }

            GameObject labelGoY = Instantiate(LabelY, this.transform);
            labelGoY.GetComponent<RectTransform>().anchoredPosition = new Vector2(4f, (i) * margin.y + (margin.y / 2));
            labelGoY.transform.GetChild(0).GetComponent<TextMeshProUGUI>().SetText(node.name.Split(' ')[0]); // first name
            //labelGoY.transform.GetComponent<RectTransform>().sizeDelta = new Vector2(7, i * 1.2f); // add line?
        }

        float maxWeight = diagram.links[0].weight;
        for (int i = 0; i < diagram.links.Count; ++i)
        {
            DiagramDtos.Link link = diagram.links[i];
            if (!_labelToIndex.TryGetValue(link.source, out int s)) continue;
            if (!_labelToIndex.TryGetValue(link.target, out int t)) continue;

            float tColor = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(diagram.links[i].weight / maxWeight));

            if (element.GetComponent<RawImage>()) { // 2D
            
                if (children[s, t].GetComponent<RawImage>()) {
                    children[s, t].GetComponent<RawImage>().color = new Color(tColor, 0f, 0f);
                    children[t, s].GetComponent<RawImage>().color = new Color(tColor, 0f, 0f);
                }

            } else { // 3D cube
                Vector3 oldScale = children[s, t].transform.localScale;
                float depth = tColor * maxDepth;
                children[s, t].transform.localScale = new Vector3(oldScale.x, oldScale.y, depth);
                children[t, s].transform.localScale = new Vector3(oldScale.x, oldScale.y, depth);

                Vector3 oldPos = children[s, t].GetComponent<RectTransform>().anchoredPosition3D;

                children[s, t].GetComponent<RectTransform>().anchoredPosition3D = new Vector3(oldPos.x, oldPos.y, depth/2);
                children[s, t].GetComponent<SetColorMPB>().color = new Color(tColor, 0, 0);

                oldPos = children[t, s].GetComponent<RectTransform>().anchoredPosition3D;
                children[t, s].GetComponent<RectTransform>().anchoredPosition3D = new Vector3(oldPos.x, oldPos.y, depth/2);
                children[t, s].GetComponent<SetColorMPB>().color = new Color(tColor, 0, 0);

                //if (tColor < 0.5)
                //{
                //    children[s, t].GetComponent<SetColorMPB>().color = new Color(0.5f, 0, 0);
                //    children[t, s].GetComponent<SetColorMPB>().color = new Color(0.5f, 0, 0);
                //    //Debug.Log($"Depth = {depth}");
                //    //children[s, t].SetActive(false);
                //    //children[t, s].SetActive(false);
                //}
            }
        }
    }
}
