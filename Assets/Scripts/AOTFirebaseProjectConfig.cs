using UnityEngine;

/// <summary>
/// Public Firebase client configuration. The web API key is not a secret;
/// Firestore security rules are the authority for all writes.
/// </summary>
[CreateAssetMenu(menuName = "AOT/Online/Firebase Project Config")]
public sealed class AOTFirebaseProjectConfig : ScriptableObject
{
    [Tooltip("Firebase project ID from Project settings. Leave blank until a Firebase project is configured.")]
    public string projectId;

    [Tooltip("Firebase Web API key. This is a public client key; secure data with Firestore rules.")]
    public string webApiKey;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(projectId) &&
                                !string.IsNullOrWhiteSpace(webApiKey);
}
