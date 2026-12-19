using UnityEngine;

[CreateAssetMenu(menuName = "AOT/Discord Presence Config", fileName = "AOTDiscordPresenceConfig")]
public sealed class AOTDiscordPresenceConfig : ScriptableObject
{
    [Tooltip("Discord Developer Portal Application ID. Leave blank to disable RPC until configured.")]
    public string applicationId;
    public string largeImageKey = "eren_yeager";
    public string largeImageTooltip = "Eren Yeager";
    [Min(5)] public int refreshSeconds = 15;
}
