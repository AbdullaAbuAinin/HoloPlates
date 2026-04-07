using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LineRender : MonoBehaviour
{
    public Transform origin;
    public Transform destination;

    private LineRenderer lineRenderer;
    private float counter;
    private float dist;

    public float lineDrawSpeed = 6f;

    bool animation = false;
    // Start is called before the first frame update
    void Start()
    {
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.SetPosition(0, origin.position);
        lineRenderer.SetWidth(.45f, .45f);

        dist = Vector3.Distance(origin.position, destination.position);
    }

    // Update is called once per frame
    void Update()
    {
        if (animation && counter < dist)
        {
            counter += .1f / lineDrawSpeed;

            float x = Mathf.Lerp(0, dist, counter);

            Vector3 pointA = origin.position;
            Vector3 pointB = destination.position;

            //Get the unit vector in the desired direction, multiply by the desired length and add the starting point.
            Vector3 pointAlongline = x * Vector3.Normalize(pointB - pointA) + pointA;

            lineRenderer.SetPosition(1, pointAlongline);
        }
    }

    public void setAnimate(bool state)
    {
        this.animation = state;
        this.counter = 0;
    }
}
