using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[ExecuteInEditMode, ImageEffectAllowedInSceneView]
public class RaymarchingManager : MonoBehaviour
{
    struct ShapeDataStruct
    {
        public float blendStrength;
        public Vector2 radii;
        public Vector3 position;
        public Vector3 rotation;
        public Vector3 scale;
        public Vector4 color;

        public static int GetBytes() => sizeof(float) * (1 + 2 + 3 * 3 + 4);
    }

    struct LightStruct
    {
        public float range;
        public float angle;
        public float intensity;
        public Vector3 dir;
        public Vector3 pos;
        public Vector4 color;

        public static int GetBytes() => sizeof(float) * (3 + 3 * 2 + 4);
    }

    [Range(0f, 1f)]
    [SerializeField] private float m_ambientIntensity = .2f;
    [SerializeField] private float m_softShadowCoef = 8f;
    [SerializeField] private Color m_ambientColor = Color.white;
    [SerializeField] private bool m_paintNormals = false;

    [SerializeField] private ComputeShader m_raymarchingShader; // merged shader

    private Camera m_camera;

    private RenderTexture m_tmpRenderTex;

    private ComputeBuffer m_shapesBuffer, m_lightsBuffer;

    private LightStruct[] m_lights;
    private ShapeDataStruct[] m_shapesData;
    private List<RayMarchingShape> m_shapes;
    [SerializeField] private bool m_unlit = true;

    void OnDisable()
    {
        ReleaseRT();
        ReleaseBuffers();
    }

    void OnDestroy()
    {
        ReleaseRT();
        ReleaseBuffers();
    }

    void ReleaseRT()
    {
        if (m_tmpRenderTex != null)
        {
            m_tmpRenderTex.Release();
            DestroyImmediate(m_tmpRenderTex);
            m_tmpRenderTex = null;
        }
    }

    void ReleaseBuffers()
    {
        if (m_shapesBuffer != null) { m_shapesBuffer.Dispose(); m_shapesBuffer = null; }
        if (m_lightsBuffer != null) { m_lightsBuffer.Dispose(); m_lightsBuffer = null; }
    }
    void OnRenderImage(RenderTexture srcRenderTex, RenderTexture outRenderTex)
    {
        // Pick shader + kernel based on texture dimension (XR uses Tex2DArray)
        bool isArray = (srcRenderTex.dimension == TextureDimension.Tex2DArray);
        ComputeShader cs = m_raymarchingShader;
        if (cs == null)
        {
            Graphics.Blit(srcRenderTex, outRenderTex);
            return;
        }

        m_camera = Camera.current != null ? Camera.current : GetComponent<Camera>();
        if (m_camera == null)
        {
            Graphics.Blit(srcRenderTex, outRenderTex);
            return;
        }

        // Make temp RT match the source exactly (important for XR: Tex2D vs Tex2DArray)
        CleanOrCreateRenderTexture(srcRenderTex);

        // Build buffers
        ProcessLights();

        m_shapes = new List<RayMarchingShape>(FindObjectsOfType<RayMarchingShape>());
        if (m_shapes.Count <= 0)
        {
            Graphics.Blit(srcRenderTex, outRenderTex);
            ReleaseBuffers();
            return;
        }

        m_shapesData = new ShapeDataStruct[m_shapes.Count];
        m_shapesBuffer = new ComputeBuffer(m_shapesData.Length, ShapeDataStruct.GetBytes());
        ProcessShapes(ref m_shapes, ref m_shapesData, ref m_shapesBuffer);

        // Find the correct kernel
        int kernel = cs.FindKernel(isArray ? "CSMainArray" : "CSMain");

        // Bind + set uniforms (IMPORTANT: make this overload accept cs + kernel)
        SetupComputeShader(cs, kernel, srcRenderTex, m_tmpRenderTex, isArray);

        // Dispatch (use RT size, not camera size)
        int gridSizeX = Mathf.CeilToInt(srcRenderTex.width / 8.0f);
        int gridSizeY = Mathf.CeilToInt(srcRenderTex.height / 8.0f);
        int gridSizeZ = isArray ? Mathf.Max(1, srcRenderTex.volumeDepth) : 1;

        cs.Dispatch(kernel, gridSizeX, gridSizeY, gridSizeZ);

        Graphics.Blit(m_tmpRenderTex, outRenderTex);

        ReleaseBuffers();
    }

    void ProcessLights()
    {
        Light[] lights = FindObjectsOfType<Light>();
        m_lights = new LightStruct[lights.Length];

        for (int i = 0; i < lights.Length; i++)
        {
            m_lights[i].dir = lights[i].transform.forward;
            m_lights[i].color = lights[i].color;
            m_lights[i].intensity = lights[i].intensity;

            switch (lights[i].type)
            {
                case LightType.Point:
                    m_lights[i].angle = 360f;
                    m_lights[i].range = lights[i].range;
                    m_lights[i].pos = lights[i].transform.position;
                    break;

                case LightType.Spot:
                    m_lights[i].angle = lights[i].spotAngle;
                    m_lights[i].range = lights[i].range;
                    m_lights[i].pos = lights[i].transform.position;
                    break;

                default: // Directional (and "area treated as directional")
                    m_lights[i].angle = 360f;
                    m_lights[i].range = float.PositiveInfinity;
                    m_lights[i].pos = Vector3.positiveInfinity;
                    break;
            }
        }

        m_lightsBuffer = new ComputeBuffer(m_lights.Length, LightStruct.GetBytes());
        m_lightsBuffer.SetData(m_lights);
    }

    void CleanOrCreateRenderTexture(RenderTexture src)
    {
        // Copy *everything* important from XR source: dimension, volumeDepth, vrUsage, etc.
        var desc = src.descriptor;

        // Compute requires random write + no MSAA
        desc.enableRandomWrite = true;
        desc.msaaSamples = 1;

        // If you want, ensure a float format (but only if your shader expects it)
        // desc.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;

        bool needsRecreate =
            m_tmpRenderTex == null ||
            !DescriptorsMatch(m_tmpRenderTex.descriptor, desc);

        if (needsRecreate)
        {
            if (m_tmpRenderTex != null) m_tmpRenderTex.Release();
            m_tmpRenderTex = new RenderTexture(desc);
            m_tmpRenderTex.Create();
        }
    }

    static bool DescriptorsMatch(RenderTextureDescriptor a, RenderTextureDescriptor b)
    {
        // Compare the key fields that matter for binding compatibility
        return a.width == b.width &&
               a.height == b.height &&
               a.dimension == b.dimension &&
               a.volumeDepth == b.volumeDepth &&
               a.graphicsFormat == b.graphicsFormat &&
               a.depthBufferBits == b.depthBufferBits &&
               a.vrUsage == b.vrUsage;
    }

    void ProcessShapes(ref List<RayMarchingShape> shapes,
                       ref ShapeDataStruct[] data,
                       ref ComputeBuffer buffer)
    {
        for (int i = 0; i < shapes.Count; i++)
        {
            data[i].blendStrength = shapes[i].GetBlendStrength();
            data[i].radii = shapes[i].GetTorusR1R2();
            data[i].position = shapes[i].GetPos();
            data[i].rotation = shapes[i].GetRot();
            data[i].scale = shapes[i].GetScale();
            data[i].color = shapes[i].GetColor();
        }

        buffer.SetData(data);
    }

    void SetupComputeShader(ComputeShader cs, int kernel, RenderTexture srcTex, RenderTexture outTex, bool isArray)
    {
        // Buffers
        cs.SetBuffer(kernel, "_shapes", m_shapesBuffer);
        cs.SetInt("_numShapes", m_shapesData.Length);

        cs.SetBuffer(kernel, "_lights", m_lightsBuffer);
        cs.SetInt("_numLights", m_lights.Length);

        cs.SetInt("_unlit", m_unlit ? 1 : 0);

        // Matrices (PER-EYE for Tex2DArray XR)
        if (srcTex.dimension == TextureDimension.Tex2DArray && m_camera.stereoEnabled)
        {
            var viewL = m_camera.GetStereoViewMatrix(Camera.StereoscopicEye.Left);
            var viewR = m_camera.GetStereoViewMatrix(Camera.StereoscopicEye.Right);

            var camToWorld = new Matrix4x4[]
            {
            viewL.inverse,
            viewR.inverse
            };

            var projL = GL.GetGPUProjectionMatrix(m_camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left), true);
            var projR = GL.GetGPUProjectionMatrix(m_camera.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right), true);

            var invProj = new Matrix4x4[]
            {
            projL.inverse,
            projR.inverse
            };

            cs.SetMatrixArray("_Camera2WorldMatrix", camToWorld);
            cs.SetMatrixArray("_InverseProjectionMatrix", invProj);
        }
        else
        {
            // mono fallback (also fills both slots so the array shader is happy)
            var camToWorld = m_camera.cameraToWorldMatrix;
            var invProj = GL.GetGPUProjectionMatrix(m_camera.projectionMatrix, true).inverse;

            cs.SetMatrixArray("_Camera2WorldMatrix", new[] { camToWorld, camToWorld });
            cs.SetMatrixArray("_InverseProjectionMatrix", new[] { invProj, invProj });
        }

        // Textures (names differ per kernel in merged shader)
        if (isArray)
        {
            cs.SetTexture(kernel, "_srcTexArray", srcTex);
            cs.SetTexture(kernel, "_outTexArray", outTex);
        }
        else
        {
            cs.SetTexture(kernel, "_srcTex2D", srcTex);
            cs.SetTexture(kernel, "_outTex2D", outTex);
        }

        // Params
        cs.SetFloat("_Ka", m_ambientIntensity);
        cs.SetVector("_ambientColor", m_ambientColor);
        cs.SetFloat("_Ksh", m_softShadowCoef);
        cs.SetInt("_paintNormals", m_paintNormals ? 1 : 0);
    }


}
