using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Serialization;
using Vector3 = UnityEngine.Vector3;

public class DisturbObjectComponent : MonoBehaviour
{
    public enum DisturbObjectState
    {
        Static,
        SelfRotate,
        StraightLineMove,
        RevolveAroundTarget,
        ShakeScale,
        Count,
    }

    public enum PopUpMethod
    {
        Suddenly,
        GraduallyInScale,
        GraduallyInAlpha,
    }
    
    [SerializeField] private float PopUpTime = 0f;
    [SerializeField] private float ExitDuration = 10f;
    public DisturbObjectState ObjectState;
    [SerializeField] private PopUpMethod popUpMethod;
    [SerializeField] private MeshRenderer meshRenderer;

    [Space(20)]
    [Header("Appendix")] 
    [SerializeField] private Transform straightMoveTargetPos;
    [SerializeField] private float straightMoveSpeedPerSec = 4f;
    [SerializeField] private Ease straightMoveEaseMode = Ease.Linear;
    
    [Space]
    [SerializeField] private float selfRotateAnglePerSec = 20;
    [SerializeField] private float revolveRotateAnglePerSec = 50;
    
    [Space]
    [SerializeField] private float graduallyPopUpInScaleDuration = 1f;
    [SerializeField] private Ease graduallyPopUpInScaleEaseMode = Ease.Flash;

    public float MaxExistDuration => PopUpTime + ExitDuration;
    
    public static int STRAIGHT_MOVE_ID = 0;
    
    private Vector3 _straightMoveTargetPos;
    private float _popUpTimeCD;
    private float _exitDurationCD;

    private Vector3 _initialScale;

    private bool _isShowUp = false;
    private bool _isInStraightMoving = false;
    private string _straightMoveID = "STRAIGHT_MOVE_";

    private bool _isShakeScale = false;
    
    void Start()
    {
        _popUpTimeCD = PopUpTime;
        _exitDurationCD = ExitDuration;

        _straightMoveTargetPos = straightMoveTargetPos.position;
        _straightMoveID += (STRAIGHT_MOVE_ID++);
    }
    
    void Update()
    {
        UpdateAppearance();
        if (_popUpTimeCD > 0)
        {
            _isShowUp = false;
            _popUpTimeCD -= Time.deltaTime;
            return;
        }

        if (_exitDurationCD <= 0)
        {
            _isShowUp = false;
            return;
        }

        if (_isShowUp == false)
        {
            _isShowUp = true;
            if (popUpMethod == PopUpMethod.GraduallyInScale)
            {
                _initialScale = transform.localScale;
                transform.localScale = Vector3.zero;
                transform.DOScale(_initialScale, graduallyPopUpInScaleDuration)
                    .SetEase(graduallyPopUpInScaleEaseMode);
            }

        }
        
        _exitDurationCD -= Time.deltaTime;

        switch (ObjectState)
        {
            case DisturbObjectState.Static:
            {
                break;
            }

            case DisturbObjectState.SelfRotate:
            {
                transform.Rotate(transform.up, selfRotateAnglePerSec * Time.deltaTime);
                break;
            }

            case DisturbObjectState.RevolveAroundTarget:
            {
                var targetPos = ThreeDCalibrationManager.Instance.GetTargetObjectPos();
                transform.RotateAround(targetPos, transform.up, revolveRotateAnglePerSec * Time.deltaTime);
                
                break;
            }

            case DisturbObjectState.StraightLineMove:
            {
                if (_isInStraightMoving)
                {
                    break;
                }

                _isInStraightMoving = true;
                var distance = Vector3.Distance(transform.position, _straightMoveTargetPos);
                var cycleDuration = distance / straightMoveSpeedPerSec;

                transform.DOMove(_straightMoveTargetPos, cycleDuration).SetLoops(-1, LoopType.Yoyo).SetEase(straightMoveEaseMode);
                break;
            }
        }

    }

    private void UpdateAppearance()
    {
        meshRenderer.enabled = _isShowUp;
    }
}
