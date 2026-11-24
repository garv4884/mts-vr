namespace MAGES.ExampleScene
{
    using UnityEngine;

    /// <summary>
    /// A Class that manages the skin collider of the SkinBox.
    /// Optimized for high performance and zero-GC allocations during interaction.
    /// </summary>
    public class SkinBoxMeshCollider : MonoBehaviour
    {
        [SerializeField]
        private GameObject meshColliderObject = null;

        [SerializeField]
        private GameObject toolObject = null;

        private SkinnedMeshRenderer skinnedMesh = null;
        private MeshCollider meshCollider = null;
        private Mesh bakeMesh = null;
        private string cachedToolCloneName = string.Empty;

        private bool isInteracting = false;

        private void Awake()
        {
            if (meshColliderObject != null)
            {
                skinnedMesh = meshColliderObject.GetComponent<SkinnedMeshRenderer>();
                meshCollider = meshColliderObject.GetComponent<MeshCollider>();
            }

            if (toolObject != null)
            {
                cachedToolCloneName = toolObject.name + "(Clone)";
            }

            bakeMesh = new Mesh { name = "SkinBoxBakeMesh" };
        }

        /// <summary>
        /// Start function.
        /// </summary>
        public void Start()
        {
            UpdateMeshCollider();
        }

        /// <summary>
        /// Update is called once per frame.
        /// </summary>
        public void Update()
        {
            if (isInteracting)
            {
                UpdateMeshCollider();
                isInteracting = false;
            }
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!string.IsNullOrEmpty(cachedToolCloneName) && collision.transform.root.name == cachedToolCloneName)
            {
                isInteracting = true;
            }
            else
            {
                isInteracting = false;
            }
        }

        private void UpdateMeshCollider()
        {
            if (skinnedMesh == null || meshCollider == null || bakeMesh == null)
            {
                return;
            }

            skinnedMesh.BakeMesh(bakeMesh);
            meshCollider.sharedMesh = null;
            meshCollider.sharedMesh = bakeMesh;
        }

        private void OnDestroy()
        {
            if (bakeMesh != null)
            {
                Destroy(bakeMesh);
                bakeMesh = null;
            }
        }
    }
}