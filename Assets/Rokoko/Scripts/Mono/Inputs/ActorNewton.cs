using Rokoko.Core;
using Rokoko.Helper;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Rokoko.Inputs
{
    public class ActorNewton : Actor
    {
        private const int HEAD_TO_MATERIAL_INDEX = 5;
        private const int JOINT_TO_MATERIAL_INDEX = 1;

        [Header("Newton materials")]
        [SerializeField] protected Renderer meshRenderer = null;
        [SerializeField] private Material bodyMaterial = null;
        [SerializeField] private Material faceInvisibleMaterial = null;
        public bool autoHideFaceWhenInactive = false;
        [Header("Visibility")]
        [Tooltip("When true, Newton mesh is never rendered (used for VR / invisible proxy mode).")]
        [SerializeField] public bool hideMeshRenderer = false;

        /// <summary>
        /// Global switch to hide all Newton avatar body/face renderers across all instances.
        /// Controlled dynamically by RokokoHandStreamSource or custom integrations.
        /// </summary>
        public static bool HideAllNewtonRenderers = false;

        protected Material[] meshMaterials;

        private Renderer[] allRenderersCache;

        private void SuppressAllRenderers()
        {
            if (allRenderersCache == null || allRenderersCache.Length == 0)
                allRenderersCache = GetComponentsInChildren<Renderer>(true);

            for (int i = 0; i < allRenderersCache.Length; i++)
            {
                if (allRenderersCache[i] != null && allRenderersCache[i].enabled)
                    allRenderersCache[i].enabled = false;
            }

            if (face != null && face.gameObject.activeSelf)
                face.gameObject.SetActive(false);
        }

        #region Initialize

        protected override void Awake()
        {
            base.Awake();
            InitializeMaterials();

            bool hide = hideMeshRenderer || HideAllNewtonRenderers;
            if (hide)
            {
                SuppressAllRenderers();
            }
        }

        private void InitializeMaterials()
        {
            // Clone the material, so not to affect other objects
            bodyMaterial = Material.Instantiate(bodyMaterial);
            meshMaterials = new Material[meshRenderer.materials.Length];
            for (int i = 0; i < meshMaterials.Length; i++)
            {
                // Keep joint material as source
                if (i == JOINT_TO_MATERIAL_INDEX)
                    meshMaterials[i] = meshRenderer.materials[i];
                else
                    meshMaterials[i] = bodyMaterial;
            }
            meshRenderer.materials = meshMaterials;
        }

        #endregion

        #region Public Methods

        public override void CreateIdle(string actorName)
        {
            base.CreateIdle(actorName);

            bool hide = hideMeshRenderer || HideAllNewtonRenderers;
            if (hide)
            {
                SuppressAllRenderers();
            }
            else if (autoHideFaceWhenInactive)
            {
                face?.gameObject.SetActive(false);
            }
        }

        public override void UpdateActor(ActorFrame actorFrame)
        {
            base.UpdateActor(actorFrame);

            bool updateBody = actorFrame.meta.hasBody || actorFrame.meta.hasGloves;
            bool hide = hideMeshRenderer || HideAllNewtonRenderers;

            if (hide)
            {
                SuppressAllRenderers();
            }
            else
            {
                // Enable/Disable body renderer
                if (meshRenderer != null)
                    meshRenderer.enabled = updateBody;

                // Update material color and visibility
                UpdateMaterialColors(actorFrame);

                // Enable/Disable face renderer
                if (autoHideFaceWhenInactive)
                    face?.gameObject.SetActive(actorFrame.meta.hasFace);
            }
        }

        #endregion

        #region Internal Logic

        private void UpdateMaterialColors(ActorFrame actorFrame)
        {
            bodyMaterial.color = actorFrame.color.ToColor();
            meshMaterials[HEAD_TO_MATERIAL_INDEX] = (actorFrame.meta.hasFace) ? faceInvisibleMaterial : bodyMaterial;
            meshRenderer.materials = meshMaterials;

            face?.SetColor(actorFrame.color.ToColor());
        }

        #endregion

    }
}