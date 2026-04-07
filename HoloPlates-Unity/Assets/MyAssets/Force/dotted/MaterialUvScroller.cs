using UnityEngine;

public sealed class MaterialUvScroller : MonoBehaviour
{
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");

    [SerializeField] private LineRenderer targetLine;
    [SerializeField] private Vector2 uvScrollSpeed = new(0.1f, 0f);

    private Vector2 uvOffset;

    private void Reset()
    {
        targetLine = GetComponent<LineRenderer>();
    }

    private void Awake()
    {
        if (!targetLine) targetLine = GetComponent<LineRenderer>();
    }

    private void Update()
    {
        if (!targetLine) return;

        uvOffset += uvScrollSpeed * Time.deltaTime;
        uvOffset.x = Mathf.Repeat(uvOffset.x, 1f);
        uvOffset.y = Mathf.Repeat(uvOffset.y, 1f);

        targetLine.material.SetTextureOffset(MainTex, uvOffset);
    }

}
