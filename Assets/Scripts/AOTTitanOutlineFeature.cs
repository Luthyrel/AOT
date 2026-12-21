using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP Renderer Feature that explicitly runs all 3 passes of Hidden/AOT/TitanOutline
/// (stencil mask -> screen-space white outline -> stencil clear) for each registered Titan
/// after transparents, working in both Deferred (PC) and Forward (Mobile) rendering paths.
/// </summary>
public sealed class AOTTitanOutlineFeature : ScriptableRendererFeature
{
    public sealed class TitanOutlineGroup
    {
        public readonly List<Renderer> renderers = new List<Renderer>();
        public readonly List<int> submeshCounts = new List<int>();
    }

    private sealed class TitanOutlinePass : ScriptableRenderPass
    {
        private sealed class PassData
        {
            public Material material;
            public readonly List<TitanOutlineGroup> groups = new List<TitanOutlineGroup>();
        }

        private readonly ProfilingSampler outlineProfilingSampler = new ProfilingSampler("AOT Titan Sense Outline");

        public TitanOutlinePass(RenderPassEvent passEvent)
        {
            renderPassEvent = passEvent;
            ConfigureInput(ScriptableRenderPassInput.None);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (!OutlineEnabled || ActiveMaterial == null || ActiveGroups.Count == 0)
                return;

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView)
                return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid() || !resourceData.activeDepthTexture.IsValid())
                return;

            List<TitanOutlineGroup> validGroups = null;
            for (int i = 0; i < ActiveGroups.Count; i++)
            {
                TitanOutlineGroup group = ActiveGroups[i];
                if (group != null && group.renderers.Count > 0)
                {
                    if (validGroups == null) validGroups = new List<TitanOutlineGroup>();
                    validGroups.Add(group);
                }
            }

            if (validGroups == null || validGroups.Count == 0)
                return;

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<PassData>(
                       "AOT Titan Sense Outline", out PassData passData, outlineProfilingSampler))
            {
                passData.material = ActiveMaterial;
                passData.groups.Clear();
                passData.groups.AddRange(validGroups);

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    Material mat = data.material;
                    if (mat == null) return;

                    RasterCommandBuffer cmd = context.cmd;
                    for (int g = 0; g < data.groups.Count; g++)
                    {
                        TitanOutlineGroup group = data.groups[g];
                        if (group == null) continue;

                        int rendererCount = group.renderers.Count;
                        // Pass 0: Mask Titan interior silhouette in stencil bit 2
                        for (int r = 0; r < rendererCount; r++)
                        {
                            Renderer renderer = group.renderers[r];
                            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                            int submeshes = group.submeshCounts[r];
                            for (int s = 0; s < submeshes; s++)
                                cmd.DrawRenderer(renderer, mat, s, 0);
                        }

                        // Pass 1: Draw thin white outer contour outside stencil bit 2 (always visible)
                        for (int r = 0; r < rendererCount; r++)
                        {
                            Renderer renderer = group.renderers[r];
                            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                            int submeshes = group.submeshCounts[r];
                            for (int s = 0; s < submeshes; s++)
                                cmd.DrawRenderer(renderer, mat, s, 1);
                        }

                        // Pass 2: Clear stencil bit 2 for this Titan before drawing the next Titan
                        for (int r = 0; r < rendererCount; r++)
                        {
                            Renderer renderer = group.renderers[r];
                            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                            int submeshes = group.submeshCounts[r];
                            for (int s = 0; s < submeshes; s++)
                                cmd.DrawRenderer(renderer, mat, s, 2);
                        }
                    }
                });
            }
        }
    }

    public RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingTransparents;

    private TitanOutlinePass outlinePass;

    private static bool OutlineEnabled;
    private static Material ActiveMaterial;
    private static readonly List<TitanOutlineGroup> ActiveGroups = new List<TitanOutlineGroup>();

    public static void SetState(bool enabled, Material material, List<TitanOutlineGroup> groups)
    {
        OutlineEnabled = enabled && material != null && groups != null && groups.Count > 0;
        ActiveMaterial = OutlineEnabled ? material : null;
        ActiveGroups.Clear();
        if (OutlineEnabled)
            ActiveGroups.AddRange(groups);
    }

    public static void ClearState()
    {
        OutlineEnabled = false;
        ActiveMaterial = null;
        ActiveGroups.Clear();
    }

    public static int GetSubMeshCount(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer smr)
            return smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 0;

        if (renderer is MeshRenderer)
        {
            MeshFilter mf = renderer.GetComponent<MeshFilter>();
            return mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 0;
        }

        return 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticState()
    {
        ClearState();
    }

    public override void Create()
    {
        outlinePass = new TitanOutlinePass(injectionPoint);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!OutlineEnabled || ActiveMaterial == null || ActiveGroups.Count == 0)
            return;

        if (outlinePass == null)
            outlinePass = new TitanOutlinePass(injectionPoint);

        outlinePass.renderPassEvent = injectionPoint;
        renderer.EnqueuePass(outlinePass);
    }
}
