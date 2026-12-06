using System;
using System.Collections;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Android;

public class LocationManager : MonoBehaviour
{
    public static LocationManager Instance;

    public double latitude;
    public double longitude;
    public double altitude;
    public double horizontalAccuracy;
    public bool isLocationInitialized = false;

    private const string LocationRequestKey = "LocationPermissionRequested";
    private bool waitingForSettingsReturn;
    private bool returnedFromSettings;
    private bool startupInProgress;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private IEnumerator Start()
    {
        yield return null;
        if (startupInProgress)
            yield break;
        startupInProgress = true;

#if UNITY_ANDROID && !UNITY_EDITOR
        // STEP 1: Check/request location permission
        if (!HasLocationPermission())
        {
            bool previouslyRequested = PlayerPrefs.GetInt(LocationRequestKey, 0) == 1;

            bool showRationale = Permission.ShouldShowRequestPermissionRationale(Permission.FineLocation);

            // If Android has suppressed the permission dialog, send the user to App Settings.
            if (previouslyRequested && !showRationale)
            {
                OpenAppSettings();
                yield return WaitForSettingsReturn();
                if (!HasLocationPermission())
                {
                    QuitApp();
                    yield break;
                }
            }
            else
            {
                // First request, or a request Android still permits.
                PlayerPrefs.SetInt(LocationRequestKey, 1);
                PlayerPrefs.Save();
                yield return RequestLocationPermission();
                if (!HasLocationPermission())
                {
                    // Android permits another request after a denial.
                    showRationale = Permission.ShouldShowRequestPermissionRationale(Permission.FineLocation);
                    if (showRationale)
                    {
                        ShowToast("Location permission is required. Please allow location access.");
                        yield return new WaitForSeconds(1f);
                        yield return RequestLocationPermission();
                    }
                }
                // Still denied: open App Settings.
                if (!HasLocationPermission())
                {
                    OpenAppSettings();
                    yield return WaitForSettingsReturn();
                    if (!HasLocationPermission())
                    {
                        QuitApp();
                        yield break;
                    }
                }
            }
        }
#endif
        // STEP 2: Check device Location Services
        if (!Input.location.isEnabledByUser)
        {
            ShowToast("Location services are required. Please turn on Location.");
#if UNITY_ANDROID && !UNITY_EDITOR
            OpenLocationSettings();
            yield return WaitForSettingsReturn();
            if (!Input.location.isEnabledByUser)
            {
                QuitApp();
                yield break;
            }
#else
            yield break;
#endif
        }

        // STEP 3: Start GPS
        Input.location.Start(10f, 10f);
        int maxWait = 20;
        while (Input.location.status ==
            LocationServiceStatus.Initializing &&
            maxWait > 0)
        {
            yield return new WaitForSeconds(1f);
            maxWait--;
        }
        if (maxWait <= 0 ||
            Input.location.status == LocationServiceStatus.Failed)
        {
            Debug.LogError("Unable to determine device location.");
            QuitApp();
            yield break;
        }

        // STEP 4: Location successfully initialized
        isLocationInitialized = true;
        Debug.Log("Location initialized successfully.");
        StartCoroutine(PollLocationData());
        startupInProgress = false;
    }

    private bool HasLocationPermission()
    {
#if UNITY_ANDROID && !UNITY_EDITOR

        return Permission.HasUserAuthorizedPermission(
                Permission.FineLocation) ||
            Permission.HasUserAuthorizedPermission(
                Permission.CoarseLocation);
#else
        return true;
#endif
    }

    
    private IEnumerator RequestLocationPermission()
    {
        int responsesReceived = 0;
        var callbacks = new PermissionCallbacks();
        callbacks.PermissionGranted += permission =>
        {
            Debug.Log("Permission granted: " + permission);
            responsesReceived++;
        };
        callbacks.PermissionDenied += permission =>
        {
            Debug.LogWarning("Permission denied: " + permission);
            responsesReceived++;
        };
        Permission.RequestUserPermissions(
            new string[]
            {
                Permission.FineLocation,
                Permission.CoarseLocation
            },
            callbacks
        );
        float timeout = 60f;
        while (responsesReceived < 2 && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
        yield return null;
    }


    private IEnumerator WaitForSettingsReturn()
    {
        waitingForSettingsReturn = true;
        returnedFromSettings = false;
        float timeout = 180f;
        while (!returnedFromSettings && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
        waitingForSettingsReturn = false;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && waitingForSettingsReturn)
        {
            returnedFromSettings = true;
        }
    }

    private void OpenAppSettings()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer =
                new AndroidJavaClass(
                    "com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity =
                unityPlayer.GetStatic<AndroidJavaObject>(
                    "currentActivity"))
            using (AndroidJavaObject intent =
                new AndroidJavaObject(
                    "android.content.Intent",
                    "android.settings.APPLICATION_DETAILS_SETTINGS"))
            using (AndroidJavaClass uriClass =
                new AndroidJavaClass("android.net.Uri"))
            using (AndroidJavaObject uri =
                uriClass.CallStatic<AndroidJavaObject>(
                    "parse",
                    "package:" + Application.identifier))
            {
                intent.Call<AndroidJavaObject>("setData", uri);
                activity.Call("startActivity", intent);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("Unable to open App Settings: " + e.Message);
            QuitApp();
        }
#endif
    }

    private void OpenLocationSettings()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject intent = new AndroidJavaObject("android.content.Intent", "android.settings.LOCATION_SOURCE_SETTINGS"))
            {
                activity.Call("startActivity", intent);
            }
        }
        catch (System.Exception e)
        {
            ShowToast("Unable to open Location Settings: " + e.Message);
            QuitApp();
        }
#endif
    }

    private void QuitApp()
    {
        isLocationInitialized = false;
        Input.location.Stop();
        ShowToast("Location is required to use this application.");
        Application.Quit();
    }


    private IEnumerator PollLocationData()
    {
        while (true)
        {
            if (Input.location.status == LocationServiceStatus.Running)
            {
                latitude = Input.location.lastData.latitude;
                longitude = Input.location.lastData.longitude;
                altitude = Input.location.lastData.altitude;
                horizontalAccuracy = Input.location.lastData.horizontalAccuracy;
            }
            yield return new WaitForSeconds(5f); 
        }
    }

    public bool IsPlaceNearby(double lat, double lon, float thresholdMeters)
    {
        if (!isLocationInitialized)
        {
#if UNITY_EDITOR
            latitude = 22.3098162653237;
            longitude = 114.25834919609395;
#else
            Debug.LogWarning("Location manager is not initialized yet.");
            return false;
#endif
        }

        double distanceMeters = CalculateDistanceInMeters(latitude, longitude, lat, lon);

        //ShowToast($"Distance to target place: {distanceMeters} meters (Threshold: {thresholdMeters}m)");
        return distanceMeters <= thresholdMeters;
    }

    // Distance from the player to a place, for showing "350 m" on the place cards. false = position not known yet.
    public bool TryGetDistanceMeters(double lat, double lon, out double meters)
    {
        meters = 0;
        if (!isLocationInitialized)
        {
#if UNITY_EDITOR
            latitude = 22.3098162653237;   // same test position as in IsPlaceNearby
            longitude = 114.25834919609395;
#else
            return false;
#endif
        }

        meters = CalculateDistanceInMeters(latitude, longitude, lat, lon);
        return true;
    }

    private double CalculateDistanceInMeters(double lat1, double lon1, double lat2, double lon2)
    {
        var earthRadiusMeters = 6371e3; // Radius of Earth in meters
        var dLat = (lat2 - lat1) * (Math.PI / 180);
        var dLon = (lon2 - lon1) * (Math.PI / 180);

        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * (Math.PI / 180)) * Math.Cos(lat2 * (Math.PI / 180)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return earthRadiusMeters * c;
    }

    private void OnDisable()
    {
        Input.location.Stop();
    }

    private void ShowToast(string message)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            AndroidJavaClass unityPlayerClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            AndroidJavaObject activity = unityPlayerClass.GetStatic<AndroidJavaObject>("currentActivity");

            AndroidJavaClass toastClass = new AndroidJavaClass("android.widget.Toast");
            
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() => {
                AndroidJavaObject toastObject = toastClass.CallStatic<AndroidJavaObject>(
                    "makeText", 
                    activity, 
                    message, 
                    toastClass.GetStatic<int>("LENGTH_SHORT")
                );
                toastObject.Call("show");
            }));
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Failed to show Android Toast: " + e.Message);
        }
#else
        Debug.Log("Toast Notification: " + message);
#endif
    }
}