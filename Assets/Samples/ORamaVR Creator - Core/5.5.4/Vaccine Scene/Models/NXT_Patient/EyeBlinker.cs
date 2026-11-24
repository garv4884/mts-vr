namespace MAGES.VaccineScene
{
    using System.Collections;
    using UnityEngine;

    /// <summary>
    /// Class to control eye blinking on a character.
    /// Just attach this script to the character's head where the blink blend shape is located.
    /// Optimized with cached blend shape index to avoid repeated string searches in Update/Coroutines.
    /// </summary>
    public class EyeBlinker : MonoBehaviour
    {
        private SkinnedMeshRenderer eyeRenderer;
        private int blinkBlendShapeIndex = -1;

        [SerializeField]
        private string blinkBlendShapeName;

        [SerializeField]
        [Range (0f, 100f)]
        private float InitialBlendValue;

        [SerializeField]
        private float minBlinkDuration = 0.2f;

        [SerializeField]
        private float maxBlinkDuration = 0.4f;

        [SerializeField]
        private float minTimeBetweenBlinks = 2.0f;

        [SerializeField]
        private float maxTimeBetweenBlinks = 5.0f;

        [SerializeField]
        private float doubleBlinkChance = 0.2f;

        private bool isBlinking = false;
        private float timeSinceLastBlink = 0.0f;

        private void Start()
        {
            eyeRenderer = GetComponent<SkinnedMeshRenderer>();
            timeSinceLastBlink = Random.Range(minTimeBetweenBlinks, maxTimeBetweenBlinks);

            if (!eyeRenderer)
            {
                Debug.LogError("CharacterEyeBlinker: No SkinnedMeshRenderer found on " + gameObject.name);
                Destroy(this);
                return;
            }

            if (string.IsNullOrEmpty(blinkBlendShapeName))
            {
                Debug.LogError("CharacterEyeBlinker: No blink blend shape name set on " + gameObject.name);
                Destroy(this);
                return;
            }

            if (eyeRenderer.sharedMesh != null)
            {
                blinkBlendShapeIndex = eyeRenderer.sharedMesh.GetBlendShapeIndex(blinkBlendShapeName);
                if (blinkBlendShapeIndex < 0)
                {
                    Debug.LogWarning($"CharacterEyeBlinker: Blend shape '{blinkBlendShapeName}' not found on {gameObject.name}");
                }
            }
        }

        private void Update()
        {
            if (!isBlinking && blinkBlendShapeIndex >= 0)
            {
                timeSinceLastBlink -= Time.deltaTime;

                if (timeSinceLastBlink <= 0f)
                {
                    StartCoroutine(PerformBlink());
                    timeSinceLastBlink = Random.Range(minTimeBetweenBlinks, maxTimeBetweenBlinks);
                }
            }
        }

        private float Abs(float value)
        {
            return value < 0f ? -value : value;
        }

        private IEnumerator PerformBlink()
        {
            isBlinking = true;

            float blinkSpeed = Random.Range(1.0f / maxBlinkDuration, 1.0f / minBlinkDuration);
            float blinkDuration = Random.Range(minBlinkDuration, maxBlinkDuration);
            float startTime = Time.time;
            float elapsedTime = 0.0f;

            // Eye open
            while (elapsedTime < blinkDuration)
            {
                float blendValue = Mathf.Lerp(0f, 100f, elapsedTime / blinkDuration);
                eyeRenderer.SetBlendShapeWeight(blinkBlendShapeIndex, Abs(InitialBlendValue - blendValue));

                elapsedTime = (Time.time - startTime) * blinkSpeed;
                yield return null;
            }

            // Eye close
            while (elapsedTime > 0f)
            {
                float blendValue = Mathf.Lerp(0f, 100f, elapsedTime / blinkDuration);
                eyeRenderer.SetBlendShapeWeight(blinkBlendShapeIndex, Abs(InitialBlendValue - blendValue));

                elapsedTime = (blinkDuration - (Time.time - startTime)) * blinkSpeed;
                yield return null;
            }

            eyeRenderer.SetBlendShapeWeight(blinkBlendShapeIndex, Abs(InitialBlendValue));

            // Implement double blinks with a chance
            if (Random.value < doubleBlinkChance)
            {
                yield return new WaitForSeconds(Random.Range(0.1f, 0.3f));
                StartCoroutine(PerformBlink());
            }

            isBlinking = false;
        }
    }
}