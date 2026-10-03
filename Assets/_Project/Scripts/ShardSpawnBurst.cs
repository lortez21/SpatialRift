using System.Collections;
using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public class ShardSpawnBurst : MonoBehaviour
{
    [SerializeField, Min(0f)]
    private float playDelay = 0.2f;

    private ParticleSystem spawnParticles;
    private Coroutine playCoroutine;

    private void Awake()
    {
        spawnParticles = GetComponent<ParticleSystem>();

        ParticleSystem.MainModule main = spawnParticles.main;
        main.loop = false;
        main.playOnAwake = false;

        StopAndClear();
    }

    private void OnEnable()
    {
        if (spawnParticles == null)
            spawnParticles = GetComponent<ParticleSystem>();

        if (playCoroutine != null)
            StopCoroutine(playCoroutine);

        playCoroutine = StartCoroutine(PlayAfterDelay());
    }

    private void OnDisable()
    {
        if (playCoroutine != null)
        {
            StopCoroutine(playCoroutine);
            playCoroutine = null;
        }

        StopAndClear();
    }

    private IEnumerator PlayAfterDelay()
    {
        // Пропускаем первый кадр, чтобы осколок начал увеличиваться.
        yield return null;

        if (playDelay > 0f)
            yield return new WaitForSeconds(playDelay);

        if (!isActiveAndEnabled)
            yield break;

        spawnParticles.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );

        spawnParticles.Play(true);

        playCoroutine = null;
    }

    private void StopAndClear()
    {
        if (spawnParticles == null)
            return;

        spawnParticles.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );
    }
}