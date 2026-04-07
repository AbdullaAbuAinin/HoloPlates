using System;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed class ForceDirectedGpu : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Node
    {
        public Vector3 position;
        public float mass;
        public Vector3 velocity;
        public float pad0;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Link
    {
        public uint a;
        public uint b;
        public float weight;
        public float pad0;
    }

    readonly ComputeShader _cs;
    ComputeBuffer _nodes, _links, _forces;

    readonly int _kClear, _kRepel, _kSpring, _kIntegrate;

    public int NodeCount => _nodes?.count ?? 0;
    public int LinkCount => _links?.count ?? 0;

    public ForceDirectedGpu(ComputeShader cs)
    {
        _cs = cs;
        _kClear = _cs.FindKernel("ClearForces");
        _kRepel = _cs.FindKernel("ApplyRepulsion");
        _kSpring = _cs.FindKernel("ApplySprings");
        _kIntegrate = _cs.FindKernel("Integrate");
    }

    public void Initialize(Node[] nodes, Link[] links)
    {
        Release();

        _nodes = new ComputeBuffer(nodes.Length, Marshal.SizeOf<Node>(), ComputeBufferType.Structured);
        _links = new ComputeBuffer(links.Length, Marshal.SizeOf<Link>(), ComputeBufferType.Structured);
        _forces = new ComputeBuffer(nodes.Length, Marshal.SizeOf<Vector3>(), ComputeBufferType.Structured);

        _nodes.SetData(nodes);
        _links.SetData(links);

        BindAll();
    }

    void BindAll()
    {
        foreach (var k in new[] { _kClear, _kRepel, _kSpring, _kIntegrate })
        {
            _cs.SetBuffer(k, "nodes", _nodes);
            _cs.SetBuffer(k, "links", _links);
            _cs.SetBuffer(k, "forces", _forces);
        }
    }

    public void Step(
        float deltaTime,
        float repulsion, float springK, float restLength,
        float damping, float softening,
        float maxSpeed, float maxForce)
    {
        int n = _nodes.count;
        int e = _links.count;

        _cs.SetInt("NodeCount", n);
        _cs.SetInt("LinkCount", e);

        _cs.SetFloat("DeltaTime", deltaTime);
        _cs.SetFloat("Damping", damping);
        _cs.SetFloat("Softening", softening);

        _cs.SetFloat("Repulsion", repulsion);
        _cs.SetFloat("SpringK", springK);
        _cs.SetFloat("RestLength", restLength);

        _cs.SetFloat("MaxSpeed", maxSpeed);
        _cs.SetFloat("MaxForce", maxForce);

        Dispatch1D(_kClear, n, 256);
        Dispatch1D(_kRepel, n, 128);
        Dispatch1D(_kSpring, n, 128);
        Dispatch1D(_kIntegrate, n, 256);
    }

    static int Groups(int count, int threads) => Mathf.CeilToInt(count / (float)threads);

    void Dispatch1D(int kernel, int count, int threads)
    {
        _cs.Dispatch(kernel, Groups(count, threads), 1, 1);
    }

    public void Readback(Node[] dst) => _nodes.GetData(dst);

    public void Dispose() => Release();

    public void Release()
    {
        _nodes?.Release(); _nodes = null;
        _links?.Release(); _links = null;
        _forces?.Release(); _forces = null;
    }
}