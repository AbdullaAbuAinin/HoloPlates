using UnityEngine;

public class SetColorMPB : MonoBehaviour
{
    public Color color = Color.red;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"); // URP Lit
    static readonly int ColorId = Shader.PropertyToID("_Color");     // Standard

    void Awake()
    {
        var r = GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);

        // Try both common property names; one will match depending on shader
        block.SetColor(BaseColor, color);
        block.SetColor(ColorId, color);

        r.SetPropertyBlock(block);
    }
}