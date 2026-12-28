using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Vector3 = System.Numerics.Vector3;

public class AreaBasedEyeMovementAbilityRingUI : MonoBehaviour
{
    [SerializeField] private List<SingleSectorComponent> sectors;
    
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    public void SetData(Dictionary<RelativePosition, float> data)
    {
        foreach (var pair in data)
        {
            if (pair.Key == RelativePosition.Center)
            {
                sectors[(int)RelativePosition.Center].ImageToControl.transform.localScale = new UnityEngine.Vector3(pair.Value,pair.Value,pair.Value) ;
            }
            else
            {
                sectors[(int)pair.Key].ImageToControl.fillAmount = pair.Value;
            }
        }
    }
}
