using UnityEditor;

[InitializeOnLoad]
static class AOTCommanderyRoofInstaller
{
    const string AppliedVersionKey = "AOT.Shiganshina.CommanderyRoofVersion";
    const int CurrentVersion = 1;

    static AOTCommanderyRoofInstaller()
    {
        EditorApplication.delayCall += ApplyRoofUpdate;
    }

    static void ApplyRoofUpdate()
    {
        if (EditorPrefs.GetInt(AppliedVersionKey, 0) >= CurrentVersion) return;
        if (!AssetDatabase.IsValidFolder("Assets/Shiganshina/Meshes")) return;

        ShiganshinaSceneBuilder.RebuildCommanderyRoofMesh();
        EditorPrefs.SetInt(AppliedVersionKey, CurrentVersion);
    }
}
