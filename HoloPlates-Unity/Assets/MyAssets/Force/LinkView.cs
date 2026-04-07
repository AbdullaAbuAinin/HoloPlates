using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public sealed class LinkView : MonoBehaviour
{
    [Header("Data")]
    public NodeView sourceNode;
    public NodeView targetNode;
    public float length;
    public int weight;

    private LineRenderer _line;

    float value;

    private void Awake()
    {
        _line = GetComponent<LineRenderer>();
    }

    public bool TryApplyDto(DiagramDtos.Link link, NodeView source, NodeView target, int weightScale, float width)
    {
        if (link.weight < weightScale) return false;

        _line = GetComponent<LineRenderer>();
        sourceNode = source;
        targetNode = target;
        length = link.length;
        weight = link.weight;

        this.value = width;

        gameObject.name = $"Link from {sourceNode.name} to {targetNode.name}";

        GetComponent<Renderer>().material.color = Color.gray; // to make material an instance of the original
        _line.startWidth = width;

        return true;
    }

    private void LateUpdate()
    {
        if (!sourceNode || !targetNode || _line == null) return;

        _line.SetPosition(0, sourceNode.transform.position);
        _line.SetPosition(1, targetNode.transform.position);
    }

    public void resetSize(bool same)
    {
            if (same)
            {
                _line.startWidth = _line.endWidth = 0.003f;
            }
            else
            {
                _line.startWidth = _line.endWidth = value;
        }
    }
}
