using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildGame
{
    static void Build(BuildTarget target,string leaf)
    {
        var sqlite=AssetImporter.GetAtPath("Assets/Plugins/Windows/x86_64/sqlite3.dll") as PluginImporter;
        if(sqlite==null&&target==BuildTarget.StandaloneWindows64)throw new Exception("Windows SQLite runtime is missing. See Plugins/Windows/README.md.");
        if(sqlite!=null){
            sqlite.SetCompatibleWithAnyPlatform(false);sqlite.SetCompatibleWithEditor(false);
            sqlite.SetCompatibleWithPlatform(BuildTarget.StandaloneWindows64,true);
            sqlite.SetPlatformData(BuildTarget.StandaloneWindows64,"CPU","x86_64");sqlite.SaveAndReimport();
        }
        PlayerSettings.companyName="Dungeon mAIster";PlayerSettings.productName="Dungeon mAIster";PlayerSettings.bundleVersion="0.1.0";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone,"com.dungeonmaister.game");PlayerSettings.runInBackground=true;PlayerSettings.SplashScreen.show=false;
        PlayerSettings.defaultScreenWidth=1440;PlayerSettings.defaultScreenHeight=900;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=true;
        PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone,ApiCompatibilityLevel.NET_Standard);
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone,ManagedStrippingLevel.Disabled);
        if(target==BuildTarget.WebGL){PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;PlayerSettings.WebGL.dataCaching=true;PlayerSettings.WebGL.memorySize=256;}
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../var/builds"));Directory.CreateDirectory(root);string output=Path.Combine(root,leaf);
        var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/SampleScene.unity"},locationPathName=output,target=target,options=BuildOptions.Development});
        if(result.summary.result!=BuildResult.Succeeded)throw new Exception($"{target} build failed: {result.summary.totalErrors} errors");
        Debug.Log($"MIGRATION_BUILD_PASS: {target} {output} {result.summary.totalSize} bytes");
    }
    public static void Mac()=>Build(BuildTarget.StandaloneOSX,"mac/Dungeon mAIster.app");
    public static void Web()=>Build(BuildTarget.WebGL,"web");
    public static void Windows()=>Build(BuildTarget.StandaloneWindows64,"windows/Dungeon mAIster.exe");
    public static void Linux()=>Build(BuildTarget.StandaloneLinux64,"linux/Dungeon mAIster.x86_64");
}
public sealed class ArtImportSettings : AssetPostprocessor
{
    void OnPreprocessTexture(){if(!assetPath.StartsWith("Assets/Resources/Art/",StringComparison.Ordinal))return;var importer=(TextureImporter)assetImporter;importer.textureType=TextureImporterType.Default;importer.filterMode=FilterMode.Point;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.maxTextureSize=2048;}
}
