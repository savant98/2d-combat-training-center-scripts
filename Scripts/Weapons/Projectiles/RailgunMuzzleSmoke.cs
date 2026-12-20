using UnityEngine;

// 0.48초에 끝나는 광선과 분리해 총구의 두 번째 배기까지 월드에 남긴다.
public sealed class RailgunMuzzleSmoke : WorldEntityBase
{
    private RailgunLaserVisual visual;
    private Transform muzzle;
    private Vector2 second;
    private float heat, facing, age;
    private int playFrame;

    internal void Play(Material material, Transform anchor, float shotHeat, float heading)
    {
        visual ??= new RailgunLaserVisual(gameObject, material);
        visual.Reset();
        muzzle = anchor;
        second = Vector2.zero;
        heat = shotHeat;
        facing = heading < 0 ? -1 : 1;
        playFrame = Time.frameCount;
        age = 0;
    }

    private void LateUpdate()
    {
        if (isReturning || visual == null || playFrame == Time.frameCount) return;
        age += Time.deltaTime;
        if (age >= 1.35f)
        {
            ReturnToPool();
            return;
        }
        if (age >= .5f && muzzle != null)
        {
            if (muzzle.gameObject.activeInHierarchy) second = muzzle.position - transform.position;
            muzzle = null;
        }
        visual.Vent(age, heat, facing, second);
    }

    private void OnDisable()
    {
        muzzle = null;
        visual?.Reset();
    }

    private void OnDestroy() => visual?.Dispose();
}
