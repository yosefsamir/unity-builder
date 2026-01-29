using UnityEngine;
using UnityEditor;
using System.IO;

namespace CreatorSDK.Editor
{
    /// <summary>
    /// Utility to export the Creator SDK as a distributable package
    /// </summary>
    public static class SDKExporter
    {
        private const string SDK_PATH = "Assets/CreatorSDK";
        
        [MenuItem("Creator SDK/Export SDK Package")]
        public static void ExportSDKPackage()
        {
            string[] assetPaths = new string[]
            {
                SDK_PATH
            };
            
            string exportPath = EditorUtility.SaveFilePanel(
                "Export Creator SDK",
                "",
                "CreatorSDK.unitypackage",
                "unitypackage"
            );
            
            if (string.IsNullOrEmpty(exportPath))
                return;
            
            AssetDatabase.ExportPackage(
                assetPaths,
                exportPath,
                ExportPackageOptions.Recurse | ExportPackageOptions.IncludeDependencies
            );
            
            Debug.Log($"[CreatorSDK] SDK exported to: {exportPath}");
            EditorUtility.RevealInFinder(exportPath);
        }
        
        [MenuItem("Creator SDK/Open Documentation")]
        public static void OpenDocumentation()
        {
            string readmePath = Path.Combine(SDK_PATH, "README.md");
            
            if (File.Exists(readmePath))
            {
                var readme = AssetDatabase.LoadAssetAtPath<TextAsset>(readmePath);
                if (readme != null)
                {
                    AssetDatabase.OpenAsset(readme);
                    return;
                }
            }
            
            EditorUtility.DisplayDialog("Documentation", 
                "README.md not found. Check Assets/CreatorSDK/README.md", 
                "OK");
        }
        
        [MenuItem("Creator SDK/Create Sample Scene")]
        public static void CreateSampleScene()
        {
            // Create a new scene
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects,
                UnityEditor.SceneManagement.NewSceneMode.Single
            );
            
            // Create sample objects
            CreateSampleInteractable();
            CreateSampleTriggerZone();
            CreateSampleSpinner();
            
            // Save scene
            string scenePath = "Assets/CreatorSDK/Samples/SampleScene.unity";
            string directory = Path.GetDirectoryName(scenePath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenePath);
            
            Debug.Log($"[CreatorSDK] Sample scene created at: {scenePath}");
        }
        
        private static void CreateSampleInteractable()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "InteractableButton";
            cube.transform.position = new Vector3(-3, 0.5f, 0);
            
            var bridge = cube.AddComponent<ScenarioBridge>();
            bridge.isInteractable = true;
            bridge.interactionPrompt = "Click to toggle";
            
            // Add sample properties
            bridge.exposedProperties.Add(new ExposedProperty
            {
                propertyName = "buttonColor",
                displayName = "Button Color",
                type = PropertyType.Color,
                defaultValue = "#808080"
            });
        }
        
        private static void CreateSampleTriggerZone()
        {
            var zone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            zone.name = "TriggerZone";
            zone.transform.position = new Vector3(0, 0.25f, 0);
            zone.transform.localScale = new Vector3(4, 0.5f, 4);
            
            // Make it a trigger
            var collider = zone.GetComponent<BoxCollider>();
            collider.isTrigger = true;
            
            // Semi-transparent material
            var renderer = zone.GetComponent<Renderer>();
            var material = new Material(Shader.Find("Standard"));
            material.color = new Color(0, 1, 0, 0.3f);
            material.SetFloat("_Mode", 3); // Transparent
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = 3000;
            renderer.material = material;
            
            var bridge = zone.AddComponent<ScenarioBridge>();
            bridge.isInteractable = false;
            
            bridge.exposedProperties.Add(new ExposedProperty
            {
                propertyName = "maxObjects",
                displayName = "Max Objects",
                type = PropertyType.Int,
                defaultValue = "5",
                minValue = "1",
                maxValue = "20"
            });
        }
        
        private static void CreateSampleSpinner()
        {
            var spinner = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spinner.name = "SpinningDisplay";
            spinner.transform.position = new Vector3(3, 1, 0);
            spinner.transform.localScale = new Vector3(1, 0.1f, 1);
            
            var bridge = spinner.AddComponent<ScenarioBridge>();
            bridge.isInteractable = true;
            bridge.interactionPrompt = "Click to toggle rotation";
            
            bridge.exposedProperties.Add(new ExposedProperty
            {
                propertyName = "rotationSpeed",
                displayName = "Rotation Speed",
                type = PropertyType.Float,
                defaultValue = "45",
                minValue = "0",
                maxValue = "360"
            });
        }
    }
}
