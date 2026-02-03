using UnityEngine;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using System;
using System.IO;
using System.Collections.Generic;
using CreatorSDK;

public class ContentConverter
{
    public static void Execute()
    {
        Debug.Log("=== ContentConverter: Starting ===");

        try
        {
            // Parse command-line arguments
            string packagePath = GetArg("-packagePath");
            string assetId = GetArg("-assetId");
            // Use -targetPlatform to avoid conflict with Unity's built-in -buildTarget argument
            string buildTargetStr = GetArg("-targetPlatform");

            Debug.Log($"Package Path: {packagePath}");
            Debug.Log($"Asset ID: {assetId}");
            Debug.Log($"Build Target: {buildTargetStr}");

            // Validate inputs
            if (string.IsNullOrEmpty(packagePath) || !File.Exists(packagePath))
            {
                throw new Exception($"Package file not found: {packagePath}");
            }

            if (string.IsNullOrEmpty(assetId))
            {
                throw new Exception("Asset ID is required");
            }

            #region Step 1: Import the Unity Package
            Debug.Log($"Step 1: Importing package from {packagePath}...");
            
            // Extract the .unitypackage (it's a tar.gz file)
            string extractPath = Path.Combine(Application.dataPath, "_TempExtract");
            if (Directory.Exists(extractPath))
            {
                Directory.Delete(extractPath, true);
            }
            Directory.CreateDirectory(extractPath);
            
            Debug.Log($"Extracting package to: {extractPath}");
            
            // Use tar to extract the package
            var processInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "tar",
                Arguments = $"-xzf \"{packagePath}\" -C \"{extractPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            
            var process = System.Diagnostics.Process.Start(processInfo);
            process.WaitForExit();
            
            if (process.ExitCode != 0)
            {
                string error = process.StandardError.ReadToEnd();
                throw new Exception($"Failed to extract package: {error}");
            }
            
            Debug.Log("Package extracted successfully.");
            
            // Copy extracted files to Assets folder
            string targetFolder = Path.Combine(Application.dataPath, $"_TempExport_{assetId}");
            if (Directory.Exists(targetFolder))
            {
                Directory.Delete(targetFolder, true);
            }
            Directory.CreateDirectory(targetFolder);
            
            // Find and copy asset files from extracted package
            CopyExtractedFiles(extractPath, targetFolder, assetId);
            
            // Clean up extraction folder
            Directory.Delete(extractPath, true);
            
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("Package imported successfully.");
            #endregion

            #region Step 2: Find and read metadata JSON from imported assets
            Debug.Log($"Step 2: Looking for metadata JSON file: {assetId}_metadata.json...");
            
            // First try: Direct path search in Assets folder
            string expectedFolder = $"Assets/_TempExport_{assetId}";
            string expectedMetadataPath = $"{expectedFolder}/{assetId}_metadata.json";
            
            Debug.Log($"Checking expected path: {expectedMetadataPath}");
            
            if (File.Exists(Path.Combine(Application.dataPath.Replace("Assets", ""), expectedMetadataPath)))
            {
                Debug.Log($"Found metadata at expected location: {expectedMetadataPath}");
            }
            else
            {
                Debug.LogWarning($"Metadata not at expected path. Searching...");
                // Search for files with the pattern
                string[] foundFiles = Directory.GetFiles(Application.dataPath, $"{assetId}_metadata.json", SearchOption.AllDirectories);
                
                if (foundFiles.Length > 0)
                {
                    expectedMetadataPath = "Assets" + foundFiles[0].Substring(Application.dataPath.Length).Replace("\\", "/");
                    Debug.Log($"Found metadata at: {expectedMetadataPath}");
                }
                else
                {
                    throw new Exception($"Metadata JSON file not found: {assetId}_metadata.json. Package may not have been imported correctly.");
                }
            }
            
            AssetDatabase.Refresh();
            TextAsset metadataAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(expectedMetadataPath);
            if (metadataAsset == null)
            {
                throw new Exception($"Failed to load metadata file at: {expectedMetadataPath}");
            }

            AssetMetadata metadata = JsonUtility.FromJson<AssetMetadata>(metadataAsset.text);

            if (metadata == null || string.IsNullOrEmpty(metadata.assetId) || string.IsNullOrEmpty(metadata.originalName))
            {
                throw new Exception("Invalid JSON: missing assetId or originalName");
            }

            Debug.Log($"Asset ID: {metadata.assetId}");
            Debug.Log($"Original Name: {metadata.originalName}");
            Debug.Log($"Display Name: {metadata.displayName}");
            #endregion

            #region Step 3: Find the imported prefab using the assetId
            Debug.Log($"Step 3: Finding prefab: {assetId}.prefab...");
            string[] prefabGuids = AssetDatabase.FindAssets($"{assetId} t:Prefab");

            if (prefabGuids.Length == 0)
            {
                throw new Exception($"Prefab not found: {assetId}.prefab");
            }

            string prefabPath = AssetDatabase.GUIDToAssetPath(prefabGuids[0]);
            Debug.Log($"Found prefab at: {prefabPath}");
            #endregion

            #region Step 3.5: Reconnect Lua scripts to ScenarioBridge components
            Debug.Log("Step 3.5: Reconnecting Lua scripts to ScenarioBridge components...");
            ReconnectLuaScripts(prefabPath, expectedFolder, metadata);
            #endregion

            #region Step 4: Setup Addressables
            Debug.Log("Step 4: Setting up Addressables...");
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;

            if (settings == null)
            {
                Debug.Log("Addressables not initialized. Creating default settings...");
                settings = AddressableAssetSettings.Create(
                    AddressableAssetSettingsDefaultObject.kDefaultConfigFolder,
                    AddressableAssetSettingsDefaultObject.kDefaultConfigAssetName,
                    true,
                    true
                );
                Debug.Log("Addressables initialized successfully.");
            }

            // Find or create the RemoteContent group
            AddressableAssetGroup group = settings.FindGroup("RemoteContent");
            if (group == null)
            {
                Debug.Log("Creating 'RemoteContent' group with bundle schemas...");
                
                // Create group with proper template that includes bundling schemas
                var groupTemplate = settings.GetGroupTemplateObject(0) as UnityEditor.AddressableAssets.Settings.AddressableAssetGroupTemplate;
                if (groupTemplate != null)
                {
                    group = settings.CreateGroup("RemoteContent", false, false, true, null, groupTemplate.GetTypes());
                }
                else
                {
                    group = settings.CreateGroup("RemoteContent", false, false, true, null);
                    // Manually add required schemas
                    group.AddSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema>();
                    group.AddSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.ContentUpdateGroupSchema>();
                }
            }
            
            // Configure for remote/bundled building
            var bundleSchema = group.GetSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema>();
            if (bundleSchema == null)
            {
                Debug.Log("Adding BundledAssetGroupSchema...");
                bundleSchema = group.AddSchema<UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema>();
            }
            
            // Set to build bundles (not local)
            bundleSchema.IncludeInBuild = true;
            bundleSchema.BundleMode = UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundlePackingMode.PackTogether;
            bundleSchema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
            bundleSchema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
            
            Debug.Log($"Bundle BuildPath: {bundleSchema.BuildPath.GetValue(settings)}");
            Debug.Log($"Bundle LoadPath: {bundleSchema.LoadPath.GetValue(settings)}");

            // Add asset to Addressables with assetId as the address
            Debug.Log($"Adding asset to Addressables with address: {metadata.assetId}");
            string prefabGuid = AssetDatabase.AssetPathToGUID(prefabPath);
            AddressableAssetEntry entry = settings.CreateOrMoveEntry(prefabGuid, group);
            entry.address = metadata.assetId;
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryModified, entry, true);
            AssetDatabase.SaveAssets();
            Debug.Log("Asset added to Addressables successfully.");
            #endregion

            #region Step 5: Switch build target
            Debug.Log($"Step 5: Switching to build target: {buildTargetStr}");
            BuildTarget buildTarget = ParseBuildTarget(buildTargetStr);
            BuildTargetGroup buildTargetGroup = GetBuildTargetGroup(buildTarget);
            
            Debug.Log($"Current active build target: {EditorUserBuildSettings.activeBuildTarget}");
            Debug.Log($"Requested build target: {buildTarget}");
            Debug.Log($"Build target group: {buildTargetGroup}");
            
            if (EditorUserBuildSettings.activeBuildTarget != buildTarget)
            {
                Debug.Log($"Switching build target from {EditorUserBuildSettings.activeBuildTarget} to {buildTarget}...");
                bool switchResult = EditorUserBuildSettings.SwitchActiveBuildTarget(buildTargetGroup, buildTarget);
                Debug.Log($"SwitchActiveBuildTarget result: {switchResult}");
                
                if (!switchResult)
                {
                    Debug.LogWarning($"Failed to switch build target. Make sure the {buildTarget} build support module is installed.");
                }
                
                // Verify the switch happened
                Debug.Log($"Active build target after switch: {EditorUserBuildSettings.activeBuildTarget}");
            }
            else
            {
                Debug.Log($"Build target already set to {buildTarget}, no switch needed.");
            }
            #endregion
            
            #region Step 6: Build Addressables
            Debug.Log("Step 6: Building Addressable content...");
            AddressableAssetSettings.BuildPlayerContent();
            Debug.Log("Addressable build completed successfully.");
            #endregion

            #region  Step 7: Copy bundle files from build target folder to output folder
            Debug.Log("Step 7: Copying bundle files to output folder...");
            string outputFolder = Path.Combine(Application.dataPath, "../ServerData", assetId);
            
            // ALWAYS delete and recreate the folder to remove old bundles
            if (Directory.Exists(outputFolder))
            {
                Debug.Log($"Deleting old bundle folder: {outputFolder}");
                Directory.Delete(outputFolder, true);
            }
            Directory.CreateDirectory(outputFolder);
            Debug.Log($"Created fresh output folder: {outputFolder}");
            
            // Find bundles ONLY in the build target folder (e.g., ServerData/StandaloneLinux64/)
            // NOT in other asset ID folders!
            string serverDataRoot = Path.Combine(Application.dataPath, "../ServerData");
            string buildTargetName = GetBuildTargetName(buildTarget);
            string buildTargetFolder = Path.Combine(serverDataRoot, buildTargetName);
            
            Debug.Log($"Looking for bundles in build target folder: {buildTargetFolder}");
            
            if (Directory.Exists(buildTargetFolder))
            {
                string[] bundleFiles = Directory.GetFiles(buildTargetFolder, "*.bundle", SearchOption.AllDirectories);
                Debug.Log($"Found {bundleFiles.Length} bundle file(s) in {buildTargetName}");
                
                foreach (string bundleFile in bundleFiles)
                {
                    string fileName = Path.GetFileName(bundleFile);
                    string destPath = Path.Combine(outputFolder, fileName);
                    File.Copy(bundleFile, destPath, true);
                    Debug.Log($"Copied bundle: {fileName}");
                }
            }
            else
            {
                // Fallback: search in ServerData root but EXCLUDE other asset ID folders
                Debug.Log("Build target folder not found, searching ServerData root...");
                string[] allDirs = Directory.GetDirectories(serverDataRoot);
                
                foreach (string dir in allDirs)
                {
                    string dirName = Path.GetFileName(dir);
                    // Skip folders that look like asset IDs (GUIDs - 36 chars with dashes)
                    if (dirName.Length == 36 && dirName.Contains("-"))
                    {
                        Debug.Log($"Skipping asset folder: {dirName}");
                        continue;
                    }
                    
                    string[] bundleFiles = Directory.GetFiles(dir, "*.bundle", SearchOption.AllDirectories);
                    foreach (string bundleFile in bundleFiles)
                    {
                        string fileName = Path.GetFileName(bundleFile);
                        string destPath = Path.Combine(outputFolder, fileName);
                        File.Copy(bundleFile, destPath, true);
                        Debug.Log($"Copied bundle: {fileName}");
                    }
                }
            }
            
            // Also copy from Library folder (in case some bundles are there)
            string libraryBundleFolder = Path.Combine(Application.dataPath, "../Library/com.unity.addressables/aa");
            if (Directory.Exists(libraryBundleFolder))
            {
                string[] libraryBundles = Directory.GetFiles(libraryBundleFolder, "*.bundle", SearchOption.AllDirectories);
                foreach (string bundleFile in libraryBundles)
                {
                    string fileName = Path.GetFileName(bundleFile);
                    string destPath = Path.Combine(outputFolder, fileName);
                    if (!File.Exists(destPath))
                    {
                        File.Copy(bundleFile, destPath, true);
                        Debug.Log($"Copied bundle from Library: {fileName}");
                    }
                }
            }
            
            // Copy catalog and hash files
            string aaFolder = Path.Combine(Application.dataPath, "../Library/com.unity.addressables/aa");
            if (Directory.Exists(aaFolder))
            {
                string[] catalogFiles = Directory.GetFiles(aaFolder, "catalog.*", SearchOption.AllDirectories);
                foreach (string catalogFile in catalogFiles)
                {
                    string fileName = Path.GetFileName(catalogFile);
                    string destPath = Path.Combine(outputFolder, fileName);
                    File.Copy(catalogFile, destPath, true);
                    Debug.Log($"Copied: {fileName}");
                }
                
                // Copy settings.json
                string[] settingsFiles = Directory.GetFiles(aaFolder, "settings.json", SearchOption.AllDirectories);
                foreach (string settingsFile in settingsFiles)
                {
                    string destPath = Path.Combine(outputFolder, "settings.json");
                    File.Copy(settingsFile, destPath, true);
                    Debug.Log("Copied: settings.json");
                }
            }
            
            Debug.Log($"Output folder: {outputFolder}");
            #endregion

            #region Step 8: Clean up for next build
            Debug.Log("Step 8: Cleaning up for next build...");
            
            // Remove the imported asset folder
            string importedFolder = Path.Combine(Application.dataPath, $"_TempExport_{assetId}");
            if (Directory.Exists(importedFolder))
            {
                Directory.Delete(importedFolder, true);
                Debug.Log($"Deleted: {importedFolder}");
            }
            
            // Delete the meta file too
            string metaFile = importedFolder + ".meta";
            if (File.Exists(metaFile))
            {
                File.Delete(metaFile);
            }
            
            // Remove the entry from Addressables
            settings.RemoveAssetEntry(prefabGuid);
            Debug.Log("Removed asset from Addressables.");
            
            // Delete the RemoteContent group to start fresh next time
            if (group != null)
            {
                settings.RemoveGroup(group);
                Debug.Log("Removed RemoteContent group.");
            }
            
            // Clean the build cache
            string buildCacheFolder = Path.Combine(Application.dataPath, "../Library/com.unity.addressables");
            if (Directory.Exists(buildCacheFolder))
            {
                Directory.Delete(buildCacheFolder, true);
                Debug.Log("Cleaned Addressables build cache.");
            }
            
            // Clean up ServerData temp folders (like StandaloneLinux64) but KEEP all asset folders
            string[] serverDataFolders = Directory.GetDirectories(serverDataRoot);
            foreach (string folder in serverDataFolders)
            {
                string folderName = Path.GetFileName(folder);
                
                // Only delete build target folders (like StandaloneLinux64, StandaloneWindows64)
                // Keep all GUID folders (asset packages)
                if (folderName.StartsWith("Standalone") || folderName.StartsWith("Android") || 
                    folderName.StartsWith("iOS") || folderName.StartsWith("WebGL"))
                {
                    Directory.Delete(folder, true);
                    Debug.Log($"Cleaned temp build folder: {folder}");
                }
            }
            
            // List all packages in ServerData
            Debug.Log("Packages in ServerData:");
            foreach (string folder in Directory.GetDirectories(serverDataRoot))
            {
                Debug.Log($"  - {Path.GetFileName(folder)}");
            }
            
            // Refresh the database
            AssetDatabase.Refresh();
            
            Debug.Log($"=== ContentConverter: Finished Successfully ===");
            Debug.Log($"Bundle output: {outputFolder}");
            #endregion
        }
        catch (Exception ex)
        {
            Debug.LogError($"=== ContentConverter: FAILED ===");
            Debug.LogError($"Error: {ex.Message}");
            Debug.LogError($"Stack Trace: {ex.StackTrace}");
            EditorApplication.Exit(1);
        }
    }

    private static string GetArg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == name && i + 1 < args.Length)
            {
                return args[i + 1];
            }
        }
        return null;
    }

    private static void CopyExtractedFiles(string extractPath, string targetFolder, string assetId)
    {
        Debug.Log($"Copying extracted files to {targetFolder}...");
        
        // Unity packages are structured as folders with GUIDs containing pathname, asset, and meta files
        var directories = Directory.GetDirectories(extractPath);
        
        // The targetFolder corresponds to Assets/_TempExport_{assetId}
        // We need to extract the base folder name from the package paths
        string expectedFolderName = $"_TempExport_{assetId}";
        
        foreach (var dir in directories)
        {
            string assetFile = Path.Combine(dir, "asset");
            string pathNameFile = Path.Combine(dir, "pathname");
            
            if (File.Exists(assetFile) && File.Exists(pathNameFile))
            {
                string relativePath = File.ReadAllText(pathNameFile).Trim();
                
                // Only copy files in our asset export folder
                if (relativePath.Contains(expectedFolderName))
                {
                    // Extract the path relative to the export folder
                    // e.g., "Assets/_TempExport_xxx/Materials/mat.mat" -> "Materials/mat.mat"
                    int folderIndex = relativePath.IndexOf(expectedFolderName);
                    string subPath = relativePath.Substring(folderIndex + expectedFolderName.Length).TrimStart('/');
                    
                    // Determine the destination path, preserving directory structure
                    string destFile = Path.Combine(targetFolder, subPath);
                    string destDir = Path.GetDirectoryName(destFile);
                    
                    // Create subdirectories if needed (Materials, Meshes, Textures, etc.)
                    if (!Directory.Exists(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }
                    
                    Debug.Log($"Copying: {subPath}");
                    File.Copy(assetFile, destFile, true);
                    
                    // Copy meta file if exists
                    string metaFile = Path.Combine(dir, "asset.meta");
                    if (File.Exists(metaFile))
                    {
                        File.Copy(metaFile, destFile + ".meta", true);
                    }
                }
            }
        }
        
        Debug.Log("File copy completed.");
    }

    private static BuildTarget ParseBuildTarget(string buildTargetStr)
    {
        switch (buildTargetStr.ToLower())
        {
            case "windows":
            case "standalonewindows":
            case "standalonewindows64":
            case "win64":
                return BuildTarget.StandaloneWindows64;
            case "linux":
            case "linux64":
            case "standalonelinux":
            case "standalonelinux64":
                return BuildTarget.StandaloneLinux64;
            case "macos":
            case "osx":
            case "standaloneosx":
                return BuildTarget.StandaloneOSX;
            case "android":
                return BuildTarget.Android;
            case "ios":
                return BuildTarget.iOS;
            case "webgl":
                return BuildTarget.WebGL;
            default:
                Debug.LogWarning($"Unknown build target: {buildTargetStr}, defaulting to StandaloneWindows64");
                return BuildTarget.StandaloneWindows64;
        }
    }

    private static string GetBuildTargetName(BuildTarget target)
    {
        // Returns the folder name Unity uses for Addressables output
        switch (target)
        {
            case BuildTarget.StandaloneWindows64:
            case BuildTarget.StandaloneWindows:
                return "StandaloneWindows64";
            case BuildTarget.StandaloneLinux64:
                return "StandaloneLinux64";
            case BuildTarget.StandaloneOSX:
                return "StandaloneOSX";
            case BuildTarget.Android:
                return "Android";
            case BuildTarget.iOS:
                return "iOS";
            case BuildTarget.WebGL:
                return "WebGL";
            default:
                return target.ToString();
        }
    }

    private static BuildTargetGroup GetBuildTargetGroup(BuildTarget target)
    {
        // Returns the correct BuildTargetGroup for the given BuildTarget
        switch (target)
        {
            case BuildTarget.StandaloneWindows64:
            case BuildTarget.StandaloneWindows:
            case BuildTarget.StandaloneLinux64:
            case BuildTarget.StandaloneOSX:
                return BuildTargetGroup.Standalone;
            case BuildTarget.Android:
                return BuildTargetGroup.Android;
            case BuildTarget.iOS:
                return BuildTargetGroup.iOS;
            case BuildTarget.WebGL:
                return BuildTargetGroup.WebGL;
            default:
                return BuildTargetGroup.Standalone;
        }
    }

    /// <summary>
    /// Reconnects Lua scripts to ScenarioBridge components in the imported prefab
    /// </summary>
    private static void ReconnectLuaScripts(string prefabPath, string assetFolder, AssetMetadata metadata)
    {
        if (metadata.luaScripts == null || metadata.luaScripts.Count == 0)
        {
            Debug.Log("No Lua scripts to reconnect.");
            return;
        }

        // Load the prefab for editing
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            Debug.LogWarning($"Could not load prefab at {prefabPath}");
            return;
        }

        // Instantiate to edit
        GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (instance == null)
        {
            Debug.LogWarning("Failed to instantiate prefab for Lua script reconnection.");
            return;
        }

        bool modified = false;

        foreach (var scriptInfo in metadata.luaScripts)
        {
            Debug.Log($"Looking for script: {scriptInfo.scriptFileName} for object: {scriptInfo.objectPath}");

            // Find the script file
            string scriptPath = $"{assetFolder}/{scriptInfo.scriptFileName}";
            TextAsset luaScript = AssetDatabase.LoadAssetAtPath<TextAsset>(scriptPath);

            if (luaScript == null)
            {
                Debug.LogWarning($"Lua script not found at: {scriptPath}");
                continue;
            }

            // Find the ScenarioBridge component using the object path
            Transform target = FindByPath(instance.transform, scriptInfo.objectPath);
            if (target == null)
            {
                // Try finding by object name as fallback
                target = FindByName(instance.transform, scriptInfo.objectName);
            }

            if (target != null)
            {
                ScenarioBridge bridge = target.GetComponent<ScenarioBridge>();
                if (bridge != null)
                {
                    bridge.luaScript = luaScript;
                    modified = true;
                    Debug.Log($"Assigned Lua script to {target.name}");
                }
                else
                {
                    Debug.LogWarning($"No ScenarioBridge component found on {target.name}");
                }
            }
            else
            {
                Debug.LogWarning($"Could not find object at path: {scriptInfo.objectPath}");
            }
        }

        if (modified)
        {
            // Save changes back to prefab
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Debug.Log("Prefab saved with reconnected Lua scripts.");
        }

        // Clean up instance
        GameObject.DestroyImmediate(instance);
    }

    /// <summary>
    /// Finds a child transform by hierarchy path (e.g., "Root/Child/Grandchild")
    /// </summary>
    private static Transform FindByPath(Transform root, string path)
    {
        if (string.IsNullOrEmpty(path)) return root;

        string[] parts = path.Split('/');
        Transform current = root;

        // Skip the first part if it matches the root name
        int startIndex = (parts.Length > 0 && parts[0] == root.name) ? 1 : 0;

        for (int i = startIndex; i < parts.Length; i++)
        {
            Transform child = current.Find(parts[i]);
            if (child == null)
            {
                return null;
            }
            current = child;
        }

        return current;
    }

    /// <summary>
    /// Finds a child transform by name (recursive)
    /// </summary>
    private static Transform FindByName(Transform root, string name)
    {
        if (root.name == name) return root;

        foreach (Transform child in root)
        {
            Transform found = FindByName(child, name);
            if (found != null) return found;
        }

        return null;
    }

    [System.Serializable]
    private class ScriptInfo
    {
        public string objectPath;      // Path inside the Hierarchy (e.g., "Root/Child/Grandchild")
        public string scriptFileName;  // Name of the exported Lua script file
        public string objectName;      // Name of the GameObject with ScenarioBridge
    }

    [System.Serializable]
    private class AssetMetadata
    {
        public string assetId;
        public string displayName;
        public string description;
        public string category;
        public string[] tags;
        public string creatorId;
        public string createdAt;
        public bool hasLuaScript;
        public string originalName;
        public string renderPipeline;
        public List<ScriptInfo> luaScripts;
        public int totalScriptCount;
    }
}
