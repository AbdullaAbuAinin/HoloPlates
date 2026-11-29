using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.XR.CoreUtils;
using UnityEngine;

public class DiagramManager : MonoBehaviour
{
    [SerializeField] private GameObject ArucoPrefab;
    [SerializeField] private GameObject forceDiagramPrefab;
    [SerializeField] private GameObject theParent;
    private PoseReciever poseReciever;

    GameObject[] arucos;
    void Start()
    {
        poseReciever = GetComponent<PoseReciever>();
        StartCoroutine(loadDiagrams());

    }

    private IEnumerator loadDiagrams()
    {

        TextAsset[] files = Resources.LoadAll<TextAsset>("book_blocks_json");
        arucos = new GameObject[files.Length];

        for (int i = 0; i < files.Length; i++)
        {
            GameObject ArucoGo = Instantiate(ArucoPrefab);
            if(theParent != null)
            {
                ArucoGo.transform.SetParent(theParent.transform, false);
            }
            arucos[i] = ArucoGo;
            GameObject ForceGo = Instantiate(forceDiagramPrefab);
            ForceGo.GetComponent<DiagramHandler>().fileName = files[i].name;

            ArucoGo.transform.position = new Vector3(0, 0, i * 1);
            ArucoGo.GetComponent<ArucoHandler>().id = i;
            ArucoGo.GetComponent<ArucoHandler>().poseReciever = GetComponent<PoseReciever>();
            string rawName = files[i].name;  // book1
            ArucoGo.GetComponent<ArucoHandler>().layerName = rawName;
            string displayName = Regex.Replace(rawName, @"([a-zA-Z]+)(\d+)$", "$1 $2");

            displayName = char.ToUpper(displayName[0]) + displayName.Substring(1);

            ArucoGo.GetComponent<ArucoHandler>().Text.text = displayName;

            ForceGo.GetComponent<DiagramHandler>().matrix = ArucoGo.GetComponent<ArucoHandler>().matrix;
            ForceGo.GetComponent<DiagramHandler>().Aruco = ArucoGo;
            ForceGo.GetComponent<DiagramHandler>().loadDiagram();

            ArucoGo.GetComponent<ArucoHandler>().forceDiagram = ForceGo.GetComponent<DiagramHandler>();
            yield return StartCoroutine(ForceGo.GetComponent<DiagramHandler>().LoadDiagramRoutine());

        }

        GetComponent<PoseReciever>().arucos = arucos;
        poseReciever.startRecieving();
    }
}
