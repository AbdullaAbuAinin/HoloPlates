using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class lr_testing : MonoBehaviour
{
    [SerializeField] private Transform[] points;
    [SerializeField] private LineController lineController;
    // Start is called before the first frame update
    void Start()
    {
        lineController.setupLine(points);
    }


}
