using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class cameraInfo : MonoBehaviour
{
    void Start()
    {
        Camera cam = GetComponent<Camera>();

        //// 4×4 view (extrinsic) matrix
        //Debug.Log("V (world -> camera):\n" + cam.worldToCameraMatrix);

        //// 4×4 projection (intrinsic) matrix
        //Debug.Log("P (camera -> clip):\n" + cam.projectionMatrix);

        //// Combined VP just like in shaders
        //Matrix4x4 VP = cam.projectionMatrix * cam.worldToCameraMatrix;
        //Debug.Log("VP (world -> clip):\n" + VP);

        Matrix4x4 P = cam.projectionMatrix;
        int w = cam.pixelWidth, h = cam.pixelHeight;

        float fx = 0.5f * w * P[0, 0];
        float fy = 0.5f * h * P[1, 1];
        float cx = 0.5f * w * (1 - P[0, 2]);
        float cy = 0.5f * h * (1 + P[1, 2]);   // Unity’s Y is up
        Debug.Log(fx);
        Debug.Log(fy);
        Debug.Log(cx);
        Debug.Log(cy);

    }

}
