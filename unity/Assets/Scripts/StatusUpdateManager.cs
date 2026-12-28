using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Android;

public class StatusUpdateManager : MonoBehaviour
{

    private static StatusUpdateManager Instance;

    public static StatusUpdateManager GetInstance()
    {
        return Instance;
    }
    
    private readonly string txtFileName = "test_status.txt";
    private void Awake()
    {
        DontDestroyOnLoad(this.gameObject);
        Instance = this;
    }

    void Start()
    {
        DontDestroyOnLoad(this);
#if UNITY_ANDROID
        bool hasPermission = Permission.HasUserAuthorizedPermission(Permission.ExternalStorageRead) &&
                             Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite);

        if (!hasPermission)
        {
            Permission.RequestUserPermissions(new string[]
                { Permission.ExternalStorageRead, Permission.ExternalStorageWrite });
        }
        else
        {
            string filePath = Path.Combine(Application.persistentDataPath, txtFileName);
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }
#endif
    }

    public void SaveCurrentState(string state)
    {
        string filePath = Path.Combine(Application.persistentDataPath, txtFileName);
        File.WriteAllText(filePath, state);
    }

    void Update()
    {
        
    }
}
