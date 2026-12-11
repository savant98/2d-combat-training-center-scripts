using UnityEngine;
using System;

public abstract class CharacterController2D : MonoBehaviour
{
    [Header("Faction")]
    public Faction Faction;

    [Header("Model")]
    public GameObject model;
    public GameObject facingModel;
    public bool LockFacing = false;
    public Animator animator;
    public AnimatorOverrideController overrideAnimator;

    [Header("Collision")]
    [SerializeField] protected Collider2D col;
    [SerializeField] protected bool floorDetectionSpeedControl = true;
    [SerializeField] protected LayerMask collisionLayer;
    [SerializeField] protected float skinWidth = 0.015f;
    [SerializeField][Range(2, 100)] protected int horizontalRayCount = 4;
    [SerializeField][Range(2, 100)] protected int verticalRayCount = 4;

    [Header("Velocity Setting")]
    [SerializeField] private float externalDamp = 15f; // 외부 힘 감쇠 속도
    [SerializeField] private float maxExternalSpeed = 20f;
    public Vector2 knockbackForce = Vector2.one;
    public Vector2 Velocity; // 입력한 속도
    public Vector2 externalForce; // 반동, 넉백 같은 외부 힘 누적

    public bool IsGrounded { get; protected set; }
    public bool IgnoreExternalForces { get; set; } = false; // 대시 중 등에 사용
    public int Facing { get; protected set; } = 1;

    public event Action OnWallHit;
    public event Action OnLanded;
    public event Action OnFalled;

    protected RaycastMotor2D motor;
    public RaycastMotor2D Motor => motor;

    private bool wasGrounded;
    protected virtual void Awake()
    {
        motor = gameObject.AddComponent<RaycastMotor2D>();
        motor.SetRaycastMotor2D(col, collisionLayer, skinWidth, horizontalRayCount, verticalRayCount);
        motor.SupportsOneWayPlatforms = this is PlayerController || this is EnemyController enemy && enemy.GravityOn;
        motor.SupportsMovingPlatforms = this is PlayerController; // 움직이는 발판(승강기)에 서서 운반되는 것은 Player만(적은 통과한다)
        motor.SupportsSlopes = motor.SupportsOneWayPlatforms; // [경사] 통과 발판에 서는 개체(Player·중력 적)만 경사·레일을 걷는다
    }
    public void AddRecoil(float power, int facing)
    {
        externalForce.x += -facing * power;
    }
    public void AddKnockback(Vector2 force)
    {
        externalForce += force;
    }
    protected void ColliderActive(bool value)
    {
        col.enabled = value;
    }
    private void FixedUpdate()
    {
        // 외부 힘 무시
        Vector2 finalExternal = IgnoreExternalForces ? Vector2.zero : externalForce;

        // 외부 힘 속도 제한
        finalExternal = Vector2.ClampMagnitude(finalExternal, maxExternalSpeed);

        // 최종 속도 계산
        Vector2 finalVelocity = CalculateVelocity() + finalExternal;
        Vector2 desiredMove = finalVelocity * Time.fixedDeltaTime;

        RaycastMoveResult2D result = motor.Move(desiredMove);
        // 움직이는 발판에서 뛰어오른 순간: 발판의 위쪽 속도를 이어받는다(올라가는 승강기에서도 점프로 내릴 수 있게). 가로 속도는 외부 힘으로 남긴다.
        if (motor.TryConsumeTakeoffVelocity(out Vector2 takeoff))
        {
            Velocity.y += takeoff.y;
            if (!IgnoreExternalForces) externalForce.x += takeoff.x;
        }

        transform.position += (Vector3)result.move;
        HandleCollisionResult(result.info);

        //외부 힘 감쇠
        externalForce = Vector2.MoveTowards(externalForce, Vector2.zero, externalDamp * Time.fixedDeltaTime);
    }

    /// <summary>
    /// 자식 클래스가 자신의 속도를 결정함
    /// </summary>
    /// 
    private void HandleCollisionResult(RaycastCollisionInfo2D info)
    {
        if ((info.up || info.down) && floorDetectionSpeedControl)
            Velocity.y = 0;

        bool groundedNow = info.down && Velocity.y <= 0;

        if (!wasGrounded && groundedNow)
            OnLanded?.Invoke();

        if (wasGrounded && !groundedNow)
            OnFalled?.Invoke();

        wasGrounded = groundedNow;
        IsGrounded = groundedNow;

        if (!LockFacing)
        {
            Facing = ResolveFacing();

            facingModel.transform.localScale = new Vector3(Facing, 1, 1);
        }

        if (info.left || info.right)
            OnWallHit?.Invoke();
    }

    protected virtual int ResolveFacing() => Mathf.Abs(Velocity.x) > 0.01f ? (Velocity.x > 0f ? 1 : -1) : Facing;

    protected abstract Vector2 CalculateVelocity();
}
