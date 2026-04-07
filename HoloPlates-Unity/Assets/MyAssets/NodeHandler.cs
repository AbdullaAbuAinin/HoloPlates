using MixedReality.Toolkit;
using MixedReality.Toolkit.Input;
using MixedReality.Toolkit.Subsystems;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI; // HandJointPose, TrackedHandJoint, Handedness
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using MixedReality.Toolkit.SpatialManipulation;

public class NodeHandler : MonoBehaviour
{
    Color color;
    public GameObject child;
    private NodeView node;
    private bool _isDragging;
    private Camera _camera;
    public bool IsDragging => _isDragging;

    Vector3 worldposition;
    public Material hoverOverMaterial;

    public Transform parent;
    public bool filter;

    public Transform IndexTipRight;
    public Transform IndexTipLeft;

    public bool right;

    public DiagramHandler diagramhandler;

    private void Awake()
    {
        node = GetComponent<NodeView>();
        var cameraContainer = GameObject.FindWithTag("MainCamera").transform;
        parent = transform.parent;

        //var fingers = FindObjectsOfType<Transform>()        // active only
        //    .Where(t => t.name == "IndexTip PokeInteractor")
        //    .Select(t => t.gameObject)
        //    .ToArray();

        //if (fingers[0].transform.parent.gameObject.name.Contains("Right"))
        //{
        //    IndexTipRight = fingers[0].transform;
        //    IndexTipLeft = fingers[1].transform;

        //}
        //else
        //{
        //    IndexTipRight = fingers[1].transform;
        //    IndexTipLeft = fingers[0].transform;
        //}

        var manipulator = GetComponent<ObjectManipulator>();
        if (manipulator == null) return;

        // Make sure poke is not disabled on the underlying interactable
        manipulator.EnableInteractorType(new SystemInterfaceType(typeof(IPokeInteractor)));
    }
    private void Start() // because initiated outside of NodeMaker.cs for testing
    {
        var RayMarchingShape = this.GetComponent<RayMarchingShape>();
        var meshfilter = GetComponent<MeshFilter>();
        if (RayMarchingShape)
            color = this.gameObject.GetComponent<RayMarchingShape>().GetColor();
        else if (meshfilter)
        {
            color = GetComponent<MeshRenderer>().material.color;
        }
        else
                    color = this.gameObject.GetComponent<RawImage>().color;

    }

    public void setChild(GameObject child)
    {
        this.child = child;
    }

    public GameObject getChild()
    {
        return this.child;
    }

    public void setColor(Color color)
    {
        this.color = color;
    }



    public void changeMaterial(bool state) // hover eye gaze
    {
        if ( filter)
        {
            return;
        }
        if (this.GetComponent<MeshRenderer>())
        {
            if (state)
                this.GetComponent<MeshRenderer>().material.color = Color.red;
            else this.GetComponent<MeshRenderer>().material.color = color;
        }
        else if (this.GetComponent<RayMarchingShape>())
        {
            if (state)
            {
                this.GetComponent<RayMarchingShape>().m_color = Color.red;

            }
            else
            {
                this.GetComponent<RayMarchingShape>().m_color = color;
            }
        }

    }

    void Update()
    {
        //if (!_isDragging)
        //    return;

        // Update the position of the object to follow the mouse cursor

        //transform.position = GetMouseWorldPosition();
        //if (right)
        //    transform.position = IndexTipRight.transform.position;
        //else
        //{
        //    transform.position = IndexTipLeft.transform.position;
        //}

        //UpdateNodeStruct(_nodeBase);
    }

    public void SetDiagramHandler(DiagramHandler diagram)
    {
        this.diagramhandler = diagram;
    }

    public void setDragging(bool state)
    {
        _isDragging = state;
        float distance = Vector3.Distance(this.transform.position, IndexTipRight.position);
        //Debug.Log(distance);
        if (distance < 0.1f)
        {
            right = true;
        }
        else
        {
            right = false;
        }
        //TryGetHandWorldPosition(new Vector3(0,0,0));
    }

    public void filterSelectDeselect(bool state)
    {
        if (!diagramhandler.filter)
        {
            return;
        }
        if (state)
        {
            this.filter = true;
            if (this.GetComponent<MeshRenderer>())
            {
                this.GetComponent<MeshRenderer>().material = hoverOverMaterial;
            }
            else if (this.GetComponent<RayMarchingShape>())
            {

                    this.GetComponent<RayMarchingShape>().m_color = Color.yellow;
            }

        } else
        {
            this.filter = false;
            if (this.GetComponent<MeshRenderer>())
            {
                this.GetComponent<MeshRenderer>().material = GetComponent<NodeView>().materials[0];
            }
            else if (this.GetComponent<RayMarchingShape>())
            {
                this.GetComponent<RayMarchingShape>().m_color = color;
            }
        }
    }


}
