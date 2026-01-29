using UnityEngine;
using UnityEditor;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CreatorSDK.Editor
{
    /// <summary>
    /// Main Creator SDK Window - Batch upload prefabs with Lua scripts and metadata
    /// </summary>
    public class CreatorSDKWindow : EditorWindow
    {
        // Upload Items
        private List<UploadItem> uploadItems = new List<UploadItem>();
        private Vector2 scrollPosition;
        
        // Settings
        private string creatorId = "";
        private string serverUrl = "https://your-api.com/upload";
        private bool includeScripts = true;
        private bool validateBeforeExport = true;
        
        // UI State
        private int selectedTab = 0;
        private readonly string[] tabNames = { "Upload Assets", "Settings", "Help" };
        
        // Categories
        private readonly string[] categories = { 
            "Props", "Furniture", "Vehicles", "Characters", 
            "Environment", "Effects", "UI Elements", "Other" 
        };

        [MenuItem("Creator SDK/Asset Uploader %#u")]
        public static void ShowWindow()
        {
            var window = GetWindow<CreatorSDKWindow>("Creator SDK");
            window.minSize = new Vector2(600, 500);
        }

        private void OnEnable()
        {
            // Load saved settings
            creatorId = EditorPrefs.GetString("CreatorSDK_CreatorId", "");
            serverUrl = EditorPrefs.GetString("CreatorSDK_ServerUrl", "https://your-api.com/upload");
        }

        private void OnGUI()
        {
            DrawHeader();
            
            selectedTab = GUILayout.Toolbar(selectedTab, tabNames);
            EditorGUILayout.Space(10);
            
            switch (selectedTab)
            {
                case 0:
                    DrawUploadTab();
                    break;
                case 1:
                    DrawSettingsTab();
                    break;
                case 2:
                    DrawHelpTab();
                    break;
            }
        }

        private void DrawHeader()
        {
            EditorGUILayout.Space(10);
            
            GUIStyle headerStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 20,
                alignment = TextAnchor.MiddleCenter
            };
            
            EditorGUILayout.LabelField("Creator SDK", headerStyle);
            EditorGUILayout.LabelField("Build and Export Assets for Upload", EditorStyles.centeredGreyMiniLabel);
            
            EditorGUILayout.Space(5);
            DrawHorizontalLine();
            EditorGUILayout.Space(5);
        }

        private void DrawUploadTab()
        {
            // Drag and Drop Area
            DrawDragDropArea();
            
            EditorGUILayout.Space(10);
            
            // Items List
            DrawItemsList();
            
            EditorGUILayout.Space(10);
            
            // Action Buttons
            DrawActionButtons();
        }

        private void DrawDragDropArea()
        {
            Rect dropArea = GUILayoutUtility.GetRect(0, 60, GUILayout.ExpandWidth(true));
            
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14
            };
            
            GUI.Box(dropArea, "Drag & Drop Prefabs Here\n(or click 'Add Prefab' below)", boxStyle);
            
            // Handle Drag and Drop
            Event evt = Event.current;
            if (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform)
            {
                if (dropArea.Contains(evt.mousePosition))
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    
                    if (evt.type == EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        
                        foreach (var draggedObject in DragAndDrop.objectReferences)
                        {
                            if (draggedObject is GameObject go)
                            {
                                string path = AssetDatabase.GetAssetPath(go);
                                if (path.EndsWith(".prefab"))
                                {
                                    AddPrefabToList(go);
                                }
                            }
                        }
                    }
                    
                    evt.Use();
                }
            }
        }

        private void DrawItemsList()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Assets to Upload ({uploadItems.Count})", EditorStyles.boldLabel);
            
            if (GUILayout.Button("Add Prefab", GUILayout.Width(100)))
            {
                uploadItems.Add(new UploadItem());
            }
            
            if (GUILayout.Button("Clear All", GUILayout.Width(80)))
            {
                if (EditorUtility.DisplayDialog("Clear All", "Remove all items from the list?", "Yes", "No"))
                {
                    uploadItems.Clear();
                }
            }
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space(5);
            
            // Scrollable List
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Height(250));
            
            if (uploadItems.Count == 0)
            {
                EditorGUILayout.HelpBox("No prefabs added. Drag prefabs into the area above or click 'Add Prefab'.", MessageType.Info);
            }
            else
            {
                for (int i = 0; i < uploadItems.Count; i++)
                {
                    DrawUploadItem(uploadItems[i], i);
                }
            }
            
            EditorGUILayout.EndScrollView();
        }

        private void DrawUploadItem(UploadItem item, int index)
        {
            EditorGUILayout.BeginVertical("box");
            
            // Row 1: Prefab + Status
            EditorGUILayout.BeginHorizontal();
            
            // Status indicator
            GUIStyle statusStyle = new GUIStyle(EditorStyles.miniLabel);
            Color statusColor = item.status switch
            {
                UploadStatus.Pending => Color.gray,
                UploadStatus.Validating => Color.yellow,
                UploadStatus.Valid => Color.green,
                UploadStatus.Invalid => Color.red,
                UploadStatus.Exporting => Color.cyan,
                UploadStatus.Done => Color.green,
                UploadStatus.Error => Color.red,
                _ => Color.gray
            };
            
            GUI.color = statusColor;
            GUILayout.Label("●", GUILayout.Width(15));
            GUI.color = Color.white;
            
            // Prefab field
            GameObject newPrefab = (GameObject)EditorGUILayout.ObjectField(
                item.prefab, typeof(GameObject), false, GUILayout.MinWidth(150));
            
            if (newPrefab != item.prefab)
            {
                item.prefab = newPrefab;
                if (newPrefab != null)
                {
                    item.displayName = newPrefab.name;
                    item.status = UploadStatus.Pending;
                    DetectLuaScript(item);
                }
            }
            
            // Remove button
            if (GUILayout.Button("X", GUILayout.Width(25)))
            {
                uploadItems.RemoveAt(index);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }
            
            EditorGUILayout.EndHorizontal();
            
            // Row 2: Metadata
            EditorGUILayout.BeginHorizontal();
            
            EditorGUILayout.LabelField("Name:", GUILayout.Width(45));
            item.displayName = EditorGUILayout.TextField(item.displayName, GUILayout.MinWidth(100));
            
            EditorGUILayout.LabelField("Category:", GUILayout.Width(60));
            item.categoryIndex = EditorGUILayout.Popup(item.categoryIndex, categories, GUILayout.Width(100));
            item.category = categories[item.categoryIndex];
            
            EditorGUILayout.EndHorizontal();
            
            // Row 3: Lua Script
            EditorGUILayout.BeginHorizontal();
            
            EditorGUILayout.LabelField("Lua Script:", GUILayout.Width(70));
            item.luaScript = (TextAsset)EditorGUILayout.ObjectField(
                item.luaScript, typeof(TextAsset), false, GUILayout.MinWidth(150));
            
            if (GUILayout.Button("Create New", GUILayout.Width(80)))
            {
                CreateNewLuaScript(item);
            }
            
            EditorGUILayout.EndHorizontal();
            
            // Row 4: Description
            EditorGUILayout.LabelField("Description:");
            item.description = EditorGUILayout.TextArea(item.description, GUILayout.Height(40));
            
            // Row 5: Tags
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Tags:", GUILayout.Width(40));
            item.tags = EditorGUILayout.TextField(item.tags);
            EditorGUILayout.LabelField("(comma separated)", EditorStyles.miniLabel, GUILayout.Width(100));
            EditorGUILayout.EndHorizontal();
            
            // Status message
            if (!string.IsNullOrEmpty(item.statusMessage))
            {
                EditorGUILayout.HelpBox(item.statusMessage, 
                    item.status == UploadStatus.Invalid || item.status == UploadStatus.Error 
                        ? MessageType.Error 
                        : MessageType.Info);
            }
            
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(2);
        }

        private void DrawActionButtons()
        {
            DrawHorizontalLine();
            EditorGUILayout.Space(5);
            
            int validCount = uploadItems.Count(i => i.prefab != null);
            
            EditorGUI.BeginDisabledGroup(validCount == 0);
            
            EditorGUILayout.BeginHorizontal();
            
            // Validate Button
            if (GUILayout.Button("Validate All", GUILayout.Height(35)))
            {
                ValidateAllItems();
            }
            
            // Export Button
            if (GUILayout.Button($"Export Packages ({validCount})", GUILayout.Height(35)))
            {
                ExportAllPackages();
            }
            
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space(5);
            
            // Full Process Button
            GUIStyle bigButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold
            };
            
            if (GUILayout.Button($"Validate & Export All ({validCount})", bigButtonStyle, GUILayout.Height(45)))
            {
                ValidateAndExportAll();
            }
            
            EditorGUI.EndDisabledGroup();
        }

        private void DrawSettingsTab()
        {
            EditorGUILayout.LabelField("Creator Settings", EditorStyles.boldLabel);
            EditorGUILayout.Space(10);
            
            EditorGUILayout.LabelField("Creator ID:");
            creatorId = EditorGUILayout.TextField(creatorId);
            EditorGUILayout.HelpBox("Your unique creator identifier. This will be embedded in all exports.", MessageType.Info);
            
            EditorGUILayout.Space(10);
            
            EditorGUILayout.LabelField("Server URL:");
            serverUrl = EditorGUILayout.TextField(serverUrl);
            
            EditorGUILayout.Space(10);
            
            EditorGUILayout.LabelField("Export Options", EditorStyles.boldLabel);
            includeScripts = EditorGUILayout.Toggle("Include Lua Scripts", includeScripts);
            validateBeforeExport = EditorGUILayout.Toggle("Validate Before Export", validateBeforeExport);
            
            EditorGUILayout.Space(20);
            
            if (GUILayout.Button("Save Settings"))
            {
                EditorPrefs.SetString("CreatorSDK_CreatorId", creatorId);
                EditorPrefs.SetString("CreatorSDK_ServerUrl", serverUrl);
                EditorUtility.DisplayDialog("Settings Saved", "Your settings have been saved.", "OK");
            }
            
            EditorGUILayout.Space(20);
            
            EditorGUILayout.LabelField("Tools", EditorStyles.boldLabel);
            
            if (GUILayout.Button("Open Export Folder"))
            {
                string exportPath = Path.Combine(Application.dataPath, "../ExportedPackages");
                if (Directory.Exists(exportPath))
                {
                    EditorUtility.RevealInFinder(exportPath);
                }
                else
                {
                    EditorUtility.DisplayDialog("Folder Not Found", "No exports yet. Export some packages first.", "OK");
                }
            }
        }

        private void DrawHelpTab()
        {
            EditorGUILayout.LabelField("How to Use Creator SDK", EditorStyles.boldLabel);
            EditorGUILayout.Space(10);
            
            EditorGUILayout.HelpBox(
                "1. PREPARE YOUR PREFAB\n" +
                "   - Create your 3D model/prefab in Unity\n" +
                "   - Attach the 'ScenarioBridge' component for runtime behavior\n" +
                "   - Create a Lua script for custom logic\n\n" +
                "2. ADD TO UPLOAD LIST\n" +
                "   - Drag prefabs into the drop area or click 'Add Prefab'\n" +
                "   - Fill in the metadata (name, category, description, tags)\n" +
                "   - Attach your Lua script if applicable\n\n" +
                "3. VALIDATE\n" +
                "   - Click 'Validate All' to check for issues\n" +
                "   - Fix any errors shown in red\n\n" +
                "4. EXPORT\n" +
                "   - Click 'Export Packages' to generate .unitypackage files\n" +
                "   - Upload the generated packages to the server",
                MessageType.None);
            
            EditorGUILayout.Space(20);
            
            EditorGUILayout.LabelField("Lua Script API", EditorStyles.boldLabel);
            EditorGUILayout.Space(5);
            
            EditorGUILayout.HelpBox(
                "Available Functions in Lua:\n\n" +
                "-- Lifecycle\n" +
                "function OnStart() end\n" +
                "function OnUpdate(deltaTime) end\n\n" +
                "-- Interactions\n" +
                "function OnInteract(userId) end\n" +
                "function OnTriggerEnter(other) end\n" +
                "function OnTriggerExit(other) end\n\n" +
                "-- Properties\n" +
                "function OnPropertyChanged(name, value) end\n\n" +
                "-- Built-in Commands\n" +
                "self:SetPosition(x, y, z)\n" +
                "self:SetRotation(x, y, z)\n" +
                "self:SetScale(x, y, z)\n" +
                "self:PlayAnimation(name)\n" +
                "self:SetColor(r, g, b, a)\n" +
                "self:Log(message)",
                MessageType.None);
            
            EditorGUILayout.Space(10);
            
            if (GUILayout.Button("Create Sample Prefab with Lua"))
            {
                CreateSamplePrefab();
            }
        }

        #region Helper Methods

        private void AddPrefabToList(GameObject prefab)
        {
            // Check if already in list
            if (uploadItems.Any(i => i.prefab == prefab))
            {
                Debug.LogWarning($"[CreatorSDK] {prefab.name} is already in the list.");
                return;
            }
            
            var item = new UploadItem
            {
                prefab = prefab,
                displayName = prefab.name,
                category = "Props",
                categoryIndex = 0,
                status = UploadStatus.Pending
            };
            
            DetectLuaScript(item);
            uploadItems.Add(item);
        }

        private void DetectLuaScript(UploadItem item)
        {
            if (item.prefab == null) return;
            
            // Try to find associated Lua script
            string prefabPath = AssetDatabase.GetAssetPath(item.prefab);
            string directory = Path.GetDirectoryName(prefabPath);
            string luaPath = Path.Combine(directory, item.prefab.name + ".lua.txt");
            
            if (File.Exists(luaPath))
            {
                item.luaScript = AssetDatabase.LoadAssetAtPath<TextAsset>(luaPath);
            }
            
            // Also check for ScenarioBridge component
            var bridge = item.prefab.GetComponent<ScenarioBridge>();
            if (bridge != null && bridge.luaScript != null)
            {
                item.luaScript = bridge.luaScript;
            }
        }

        private void CreateNewLuaScript(UploadItem item)
        {
            if (item.prefab == null)
            {
                EditorUtility.DisplayDialog("Error", "Please select a prefab first.", "OK");
                return;
            }
            
            string prefabPath = AssetDatabase.GetAssetPath(item.prefab);
            string directory = Path.GetDirectoryName(prefabPath);
            string luaPath = Path.Combine(directory, item.prefab.name + ".lua.txt");
            
            string template = LuaTemplates.GetDefaultTemplate(item.prefab.name);
            
            File.WriteAllText(luaPath, template);
            AssetDatabase.Refresh();
            
            item.luaScript = AssetDatabase.LoadAssetAtPath<TextAsset>(luaPath);
            
            // Open in editor
            AssetDatabase.OpenAsset(item.luaScript);
        }

        private void ValidateAllItems()
        {
            foreach (var item in uploadItems)
            {
                if (item.prefab == null) continue;
                ValidateItem(item);
            }
        }

        private void ValidateItem(UploadItem item)
        {
            item.status = UploadStatus.Validating;
            item.statusMessage = "";
            
            // Use the comprehensive AssetValidator
            ValidationResult result = AssetValidator.ValidatePrefab(item.prefab);
            
            // Additional check: Display name is required for upload
            if (string.IsNullOrWhiteSpace(item.displayName))
            {
                result.AddError("Display name is required.");
            }
            
            // Set result based on validation
            if (result.HasErrors)
            {
                item.status = UploadStatus.Invalid;
                item.statusMessage = result.GetFullReport();
            }
            else if (result.HasWarnings)
            {
                item.status = UploadStatus.Valid;
                item.statusMessage = result.GetFullReport();
            }
            else
            {
                item.status = UploadStatus.Valid;
                item.statusMessage = "Validation passed!";
            }
        }

        private void ExportAllPackages()
        {
            var validItems = uploadItems.Where(i => i.prefab != null && i.status != UploadStatus.Invalid).ToList();
            
            if (validItems.Count == 0)
            {
                EditorUtility.DisplayDialog("No Valid Items", "Please add and validate prefabs first.", "OK");
                return;
            }
            
            string exportFolder = Path.Combine(Application.dataPath, "../ExportedPackages");
            if (!Directory.Exists(exportFolder))
            {
                Directory.CreateDirectory(exportFolder);
            }
            
            int successCount = 0;
            
            foreach (var item in validItems)
            {
                try
                {
                    ExportItem(item, exportFolder);
                    successCount++;
                }
                catch (Exception ex)
                {
                    item.status = UploadStatus.Error;
                    item.statusMessage = $"Export failed: {ex.Message}";
                    Debug.LogError($"[CreatorSDK] Failed to export {item.displayName}: {ex}");
                }
            }
            
            EditorUtility.DisplayDialog("Export Complete", 
                $"Successfully exported {successCount}/{validItems.Count} packages.\n\nLocation: {exportFolder}", 
                "OK");
            
            EditorUtility.RevealInFinder(exportFolder);
        }

        private void ExportItem(UploadItem item, string exportFolder)
        {
            item.status = UploadStatus.Exporting;
            
            // Generate unique ID
            string assetGuid = Guid.NewGuid().ToString();
            item.generatedGuid = assetGuid;
            
            // Create temp folder for this export
            string tempFolder = $"Assets/_TempExport_{assetGuid}";
            if (!Directory.Exists(tempFolder))
            {
                Directory.CreateDirectory(tempFolder);
            }
            
            try
            {
                // 1. Copy prefab with GUID name
                string originalPath = AssetDatabase.GetAssetPath(item.prefab);
                string newPrefabPath = $"{tempFolder}/{assetGuid}.prefab";
                AssetDatabase.CopyAsset(originalPath, newPrefabPath);
                
                // 2. Create metadata file
                var metadata = new AssetMetadata
                {
                    assetId = assetGuid,
                    displayName = item.displayName,
                    description = item.description,
                    category = item.category,
                    tags = string.IsNullOrEmpty(item.tags) 
                        ? new string[0] 
                        : item.tags.Split(',').Select(t => t.Trim()).ToArray(),
                    creatorId = creatorId,
                    createdAt = DateTime.UtcNow.ToString("o"),
                    hasLuaScript = item.luaScript != null,
                    originalName = item.prefab.name
                };
                
                string metadataJson = JsonUtility.ToJson(metadata, true);
                string metadataPath = $"{tempFolder}/{assetGuid}_metadata.json";
                File.WriteAllText(metadataPath, metadataJson);
                
                // CRITICAL: Import the metadata file into Unity's AssetDatabase
                // Without this, the file exists on disk but Unity won't include it in the package
                AssetDatabase.ImportAsset(metadataPath, ImportAssetOptions.ForceUpdate);
                
                // 3. Copy Lua script if exists
                List<string> assetsToExport = new List<string> { newPrefabPath, metadataPath };
                
                if (item.luaScript != null && includeScripts)
                {
                    string luaSourcePath = AssetDatabase.GetAssetPath(item.luaScript);
                    string luaDestPath = $"{tempFolder}/{assetGuid}.lua.txt";
                    AssetDatabase.CopyAsset(luaSourcePath, luaDestPath);
                    assetsToExport.Add(luaDestPath);
                }
                
                AssetDatabase.Refresh();
                
                // 4. Export package
                string packagePath = Path.Combine(exportFolder, $"{assetGuid}.unitypackage");
                
                AssetDatabase.ExportPackage(
                    assetsToExport.ToArray(),
                    packagePath,
                    ExportPackageOptions.IncludeDependencies | ExportPackageOptions.Recurse
                );
                
                item.status = UploadStatus.Done;
                item.statusMessage = $"Exported successfully!\nGUID: {assetGuid}\nPath: {packagePath}";
                
                Debug.Log($"[CreatorSDK] Exported: {item.displayName} -> {packagePath}");
            }
            finally
            {
                // Cleanup temp folder
                if (Directory.Exists(tempFolder))
                {
                    AssetDatabase.DeleteAsset(tempFolder);
                }
            }
        }

        private void ValidateAndExportAll()
        {
            if (validateBeforeExport)
            {
                ValidateAllItems();
                
                int invalidCount = uploadItems.Count(i => i.status == UploadStatus.Invalid);
                if (invalidCount > 0)
                {
                    bool proceed = EditorUtility.DisplayDialog("Validation Errors",
                        $"{invalidCount} item(s) have validation errors. Export valid items only?",
                        "Export Valid Only", "Cancel");
                    
                    if (!proceed) return;
                }
            }
            
            ExportAllPackages();
        }

        private void CreateSamplePrefab()
        {
            // Create a sample folder
            string samplePath = "Assets/CreatorSDK/Samples";
            if (!Directory.Exists(samplePath))
            {
                Directory.CreateDirectory(samplePath);
            }
            
            // Create a simple cube prefab
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "SampleInteractable";
            
            // Add ScenarioBridge component
            var bridge = cube.AddComponent<ScenarioBridge>();
            
            // Create Lua script
            string luaContent = LuaTemplates.GetInteractableTemplate("SampleInteractable");
            string luaPath = $"{samplePath}/SampleInteractable.lua.txt";
            File.WriteAllText(luaPath, luaContent);
            AssetDatabase.Refresh();
            
            bridge.luaScript = AssetDatabase.LoadAssetAtPath<TextAsset>(luaPath);
            
            // Save as prefab
            string prefabPath = $"{samplePath}/SampleInteractable.prefab";
            PrefabUtility.SaveAsPrefabAsset(cube, prefabPath);
            
            // Cleanup scene object
            DestroyImmediate(cube);
            
            AssetDatabase.Refresh();
            
            // Add to upload list
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            AddPrefabToList(prefab);
            
            EditorUtility.DisplayDialog("Sample Created", 
                $"Sample prefab created at:\n{prefabPath}\n\nIt has been added to the upload list.", 
                "OK");
            
            // Select it in project
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
        }

        private void DrawHorizontalLine()
        {
            Rect rect = EditorGUILayout.GetControlRect(false, 1);
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 1));
        }

        #endregion
    }

    #region Data Classes

    public enum UploadStatus
    {
        Pending,
        Validating,
        Valid,
        Invalid,
        Exporting,
        Done,
        Error
    }

    [Serializable]
    public class UploadItem
    {
        public GameObject prefab;
        public string displayName = "";
        public string description = "";
        public string category = "Props";
        public int categoryIndex = 0;
        public string tags = "";
        public TextAsset luaScript;
        public UploadStatus status = UploadStatus.Pending;
        public string statusMessage = "";
        public string generatedGuid = "";
    }

    [Serializable]
    public class AssetMetadata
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
    }

    #endregion
}
