namespace OramaVR.Procedures
{
    using UnityEngine;

    /// <summary>
    /// Safety net on generated tools: if physics ever throws the object out of the room (a solver blow-up
    /// with a thin, light prop) or it falls through the floor, it is put back where it spawned, at rest.
    /// Added to every generated grabbable prefab by the procedure builder.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PropGuard : MonoBehaviour
    {
        private const float MaxDistance = 8f;   // the treatment room is ~7 x 4 m
        private const float MinY = -0.5f;

        private Rigidbody body;
        private Vector3 homePos;
        private Quaternion homeRot;

        private void Start()
        {
            body = GetComponent<Rigidbody>();
            homePos = transform.position;
            homeRot = transform.rotation;
        }

        private void FixedUpdate()
        {
            Vector3 p = body.position;
            bool broken = float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z);
            if (!broken && p.y > MinY && (p - homePos).sqrMagnitude < MaxDistance * MaxDistance) return;

            Debug.LogWarning("PropGuard: " + name + " left the room (" + p + "); put back at its spawn point.");
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.position = homePos;
            body.rotation = homeRot;
            transform.SetPositionAndRotation(homePos, homeRot);
        }
    }
}
