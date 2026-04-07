using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RayMarchingShape : MonoBehaviour
{
  [SerializeField] private Vector2   m_radii = Vector2.one;
  [SerializeField] public Color     m_color     = Color.white;
  [SerializeField][Range(0,1)] private float m_blendStr = 0.1f;
  [SerializeField] private Color m_emission = Color.black;
    //TODO: Add glossiness

  public float GetBlendStrength() { return m_blendStr; }
  public Vector3 GetPos()         { return transform.position; }
  public Vector3 GetScale()       { return transform.localScale*0.5f; }
  public Vector2 GetTorusR1R2()   { return m_radii; }
  public Color GetColor()         { return m_color; }
  public Color GetEmission() { return m_emission; }
  public Vector3 GetRot()
  {
    Vector3 euler = transform.localEulerAngles;
    return euler * Mathf.Deg2Rad;
  }
  public Matrix4x4 GetTRMat()
  {
    return Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse;  }

    public void setBlendStrength(float value)
    {
        this.m_blendStr = value;
    }

    public void setColor(Color color)
    {
        this.m_color = color;
    }

    public void setSize(float size)
    {
        this.m_radii = new Vector2(size, size);
    }

}
