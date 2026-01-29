using UnityEngine;
using MoonSharp.Interpreter;
using System;
using System.Collections;
using System.Collections.Generic;

namespace CreatorSDK
{
    /// <summary>
    /// Lua execution engine using MoonSharp
    /// Attach this to any GameObject with ScenarioBridge to run Lua scripts
    /// </summary>
    [RequireComponent(typeof(ScenarioBridge))]
    [AddComponentMenu("Creator SDK/Lua Engine")]
    public class LuaEngine : MonoBehaviour
    {
        // Static registry of all LuaEngine instances for FindObject
        private static Dictionary<string, LuaEngine> luaEngineRegistry = new Dictionary<string, LuaEngine>();
        
        private Script luaScript;
        private ScenarioBridge bridge;
        
        // Cached Lua functions
        private DynValue onStartFunc;
        private DynValue onUpdateFunc;
        private DynValue onInteractFunc;
        private DynValue onTriggerEnterFunc;
        private DynValue onTriggerExitFunc;
        
        // Coroutine management
        private List<LuaCoroutineInfo> activeCoroutines = new List<LuaCoroutineInfo>();
        
        // Store the self table for external access
        private Table selfTable;
        
        private bool isInitialized = false;
        
        // Helper class to track Lua coroutines
        private class LuaCoroutineInfo
        {
            public DynValue coroutine;
            public float waitUntilTime;
            public bool isWaiting;
        }

        private void Awake()
        {
            bridge = GetComponent<ScenarioBridge>();
            
            // Register this engine in the static registry
            if (!luaEngineRegistry.ContainsKey(gameObject.name))
            {
                luaEngineRegistry[gameObject.name] = this;
            }
            
            if (bridge == null)
            {
                Debug.LogError($"[LuaEngine] No ScenarioBridge found on {gameObject.name}");
                enabled = false;
                return;
            }
            
            if (bridge.luaScript == null)
            {
                Debug.LogWarning($"[LuaEngine] No Lua script assigned on {gameObject.name}");
                enabled = false;
                return;
            }
            
            InitializeLua();
        }
        
        private void OnDestroy()
        {
            // Unregister from the static registry
            if (luaEngineRegistry.ContainsKey(gameObject.name) && luaEngineRegistry[gameObject.name] == this)
            {
                luaEngineRegistry.Remove(gameObject.name);
            }
        }

        private void InitializeLua()
        {
            try
            {
                // Create new Lua script environment
                luaScript = new Script();
                
                // Register all Unity API bindings
                RegisterAPI();
                
                // Execute the Lua script
                luaScript.DoString(bridge.luaScript.text);
                
                // Cache function references for performance
                onStartFunc = luaScript.Globals.Get("OnStart");
                onUpdateFunc = luaScript.Globals.Get("OnUpdate");
                onInteractFunc = luaScript.Globals.Get("OnInteract");
                onTriggerEnterFunc = luaScript.Globals.Get("OnTriggerEnter");
                onTriggerExitFunc = luaScript.Globals.Get("OnTriggerExit");
                
                isInitialized = true;
                Debug.Log($"[LuaEngine] ✓ Script loaded on {gameObject.name}");
            }
            catch (SyntaxErrorException ex)
            {
                Debug.LogError($"[LuaEngine] Syntax error in {gameObject.name}: {ex.DecoratedMessage}");
            }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[LuaEngine] Runtime error in {gameObject.name}: {ex.DecoratedMessage}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[LuaEngine] Error loading script on {gameObject.name}: {ex.Message}");
            }
        }

        private void RegisterAPI()
        {
            // ===== SELF TABLE (represents this GameObject) =====
            selfTable = new Table(luaScript);
            luaScript.Globals["self"] = selfTable;
            
            // --- Transform Functions ---
            selfTable["Rotate"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.Rotate(x, y, z, Space.Self);
            });
            
            selfTable["SetPosition"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.position = new Vector3(x, y, z);
            });
            
            selfTable["GetPosition"] = (Func<Table>)(() =>
            {
                Table pos = new Table(luaScript);
                pos["x"] = transform.position.x;
                pos["y"] = transform.position.y;
                pos["z"] = transform.position.z;
                return pos;
            });
            
            selfTable["SetRotation"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.eulerAngles = new Vector3(x, y, z);
            });
            
            selfTable["GetRotation"] = (Func<Table>)(() =>
            {
                Table rot = new Table(luaScript);
                rot["x"] = transform.eulerAngles.x;
                rot["y"] = transform.eulerAngles.y;
                rot["z"] = transform.eulerAngles.z;
                return rot;
            });
            
            selfTable["SetScale"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.localScale = new Vector3(x, y, z);
            });
            
            selfTable["GetScale"] = (Func<Table>)(() =>
            {
                Table scale = new Table(luaScript);
                scale["x"] = transform.localScale.x;
                scale["y"] = transform.localScale.y;
                scale["z"] = transform.localScale.z;
                return scale;
            });
            
            selfTable["Move"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.Translate(x, y, z, Space.Self);
            });
            
            selfTable["LookAt"] = (Action<float, float, float>)((x, y, z) =>
            {
                transform.LookAt(new Vector3(x, y, z));
            });
            
            // --- Visual Functions ---
            selfTable["SetColor"] = (Action<float, float, float, float>)((r, g, b, a) =>
            {
                Renderer renderer = GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.material.color = new Color(r, g, b, a);
                }
            });
            
            selfTable["SetActive"] = (Action<bool>)((active) =>
            {
                gameObject.SetActive(active);
            });
            
            // --- Animation Functions ---
            selfTable["PlayAnimation"] = (Action<string>)((animName) =>
            {
                Animator animator = GetComponent<Animator>();
                if (animator != null)
                {
                    animator.Play(animName);
                }
            });
            
            // --- Utility Functions ---
            selfTable["Log"] = (Action<string>)((msg) =>
            {
                Debug.Log($"[Lua:{gameObject.name}] {msg}");
            });
            
            selfTable["Destroy"] = (Action)(() =>
            {
                Destroy(gameObject);
            });
            
            selfTable["GetName"] = (Func<string>)(() => gameObject.name);
            
            // --- Input Functions ---
            selfTable["GetKey"] = (Func<string, bool>)((keyName) =>
            {
                try
                {
                    KeyCode key = (KeyCode)Enum.Parse(typeof(KeyCode), keyName, true);
                    return Input.GetKey(key);
                }
                catch
                {
                    Debug.LogWarning($"[LuaEngine] Unknown key: {keyName}");
                    return false;
                }
            });
            
            selfTable["GetKeyDown"] = (Func<string, bool>)((keyName) =>
            {
                try
                {
                    KeyCode key = (KeyCode)Enum.Parse(typeof(KeyCode), keyName, true);
                    return Input.GetKeyDown(key);
                }
                catch
                {
                    Debug.LogWarning($"[LuaEngine] Unknown key: {keyName}");
                    return false;
                }
            });
            
            selfTable["GetKeyUp"] = (Func<string, bool>)((keyName) =>
            {
                try
                {
                    KeyCode key = (KeyCode)Enum.Parse(typeof(KeyCode), keyName, true);
                    return Input.GetKeyUp(key);
                }
                catch
                {
                    Debug.LogWarning($"[LuaEngine] Unknown key: {keyName}");
                    return false;
                }
            });
            
            selfTable["GetMouseButton"] = (Func<int, bool>)((button) =>
            {
                return Input.GetMouseButton(button);
            });
            
            selfTable["GetMouseButtonDown"] = (Func<int, bool>)((button) =>
            {
                return Input.GetMouseButtonDown(button);
            });
            
            // --- Find Other Objects ---
            selfTable["FindObject"] = (Func<string, DynValue>)((objectName) =>
            {
                if (luaEngineRegistry.TryGetValue(objectName, out LuaEngine otherEngine))
                {
                    if (otherEngine != null && otherEngine.isInitialized && otherEngine.selfTable != null)
                    {
                        return DynValue.NewTable(otherEngine.selfTable);
                    }
                }
                
                // Fallback: try to find by searching all LuaEngines in scene
                LuaEngine[] allEngines = FindObjectsByType<LuaEngine>(FindObjectsSortMode.None);
                foreach (var engine in allEngines)
                {
                    if (engine.gameObject.name == objectName && engine.isInitialized && engine.selfTable != null)
                    {
                        return DynValue.NewTable(engine.selfTable);
                    }
                }
                
                Debug.LogWarning($"[LuaEngine] Object not found: {objectName}");
                return DynValue.Nil;
            });
            
            // ===== GLOBAL FUNCTIONS =====
            
            // Time
            luaScript.Globals["deltaTime"] = (Func<float>)(() => Time.deltaTime);
            luaScript.Globals["time"] = (Func<float>)(() => Time.time);
            
            // Print (alias for self:Log)
            luaScript.Globals["print"] = (Action<DynValue>)((val) =>
            {
                Debug.Log($"[Lua:{gameObject.name}] {val.ToObject()}");
            });
            
            // ===== COROUTINE / WAIT SUPPORT =====
            // wait(seconds) - yields the coroutine for specified seconds
            luaScript.Globals["wait"] = (Func<float, DynValue>)((seconds) =>
            {
                return DynValue.NewNumber(seconds);
            });
            
            // StartCoroutine - starts a Lua coroutine
            luaScript.Globals["StartCoroutine"] = (Action<DynValue>)((func) =>
            {
                if (func.Type == DataType.Function)
                {
                    DynValue co = luaScript.CreateCoroutine(func);
                    var info = new LuaCoroutineInfo
                    {
                        coroutine = co,
                        waitUntilTime = 0f,
                        isWaiting = false
                    };
                    activeCoroutines.Add(info);
                    
                    // Run until first yield
                    ResumeCoroutine(info);
                }
                else
                {
                    Debug.LogWarning($"[LuaEngine] StartCoroutine requires a function");
                }
            });
            
            // ===== MATH LIBRARY =====
            Table math = new Table(luaScript);
            luaScript.Globals["mathf"] = math;
            
            math["sin"] = (Func<float, float>)(Mathf.Sin);
            math["cos"] = (Func<float, float>)(Mathf.Cos);
            math["tan"] = (Func<float, float>)(Mathf.Tan);
            math["abs"] = (Func<float, float>)(Mathf.Abs);
            math["sqrt"] = (Func<float, float>)(Mathf.Sqrt);
            math["floor"] = (Func<float, float>)(Mathf.Floor);
            math["ceil"] = (Func<float, float>)(Mathf.Ceil);
            math["round"] = (Func<float, float>)(Mathf.Round);
            math["clamp"] = (Func<float, float, float, float>)(Mathf.Clamp);
            math["lerp"] = (Func<float, float, float, float>)(Mathf.Lerp);
            math["min"] = (Func<float, float, float>)(Mathf.Min);
            math["max"] = (Func<float, float, float>)(Mathf.Max);
            math["random"] = (Func<float, float, float>)((min, max) => UnityEngine.Random.Range(min, max));
            math["pi"] = Mathf.PI;
        }

        private void Start()
        {
            if (!isInitialized) return;
            CallLuaFunction(onStartFunc);
        }

        private void Update()
        {
            if (!isInitialized) return;
            CallLuaFunction(onUpdateFunc);
            
            // Process active coroutines
            UpdateCoroutines();
        }
        
        private void UpdateCoroutines()
        {
            for (int i = activeCoroutines.Count - 1; i >= 0; i--)
            {
                var info = activeCoroutines[i];
                
                // Check if waiting
                if (info.isWaiting)
                {
                    if (Time.time >= info.waitUntilTime)
                    {
                        info.isWaiting = false;
                        ResumeCoroutine(info);
                    }
                }
                
                // Remove completed coroutines
                if (info.coroutine.Coroutine.State == CoroutineState.Dead)
                {
                    activeCoroutines.RemoveAt(i);
                }
            }
        }
        
        private void ResumeCoroutine(LuaCoroutineInfo info)
        {
            try
            {
                DynValue result = info.coroutine.Coroutine.Resume();
                
                // Check if coroutine yielded a wait value
                if (result.Type == DataType.Number)
                {
                    float waitSeconds = (float)result.Number;
                    info.waitUntilTime = Time.time + waitSeconds;
                    info.isWaiting = true;
                }
            }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[LuaEngine] Coroutine error in {gameObject.name}: {ex.DecoratedMessage}");
                // Mark as dead by removing from list
                activeCoroutines.Remove(info);
            }
        }

        /// <summary>
        /// Call this when player interacts with the object
        /// </summary>
        public void OnPlayerInteract(string playerId = "Player")
        {
            if (!isInitialized) return;
            CallLuaFunction(onInteractFunc, playerId);
        }

        private void OnMouseDown()
        {
            // Simple click detection for testing
            OnPlayerInteract("MouseClick");
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!isInitialized) return;
            CallLuaFunction(onTriggerEnterFunc, other.gameObject.name);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!isInitialized) return;
            CallLuaFunction(onTriggerExitFunc, other.gameObject.name);
        }

        private void CallLuaFunction(DynValue func, params object[] args)
        {
            if (func == null || func.IsNil()) return;
            
            try
            {
                if (args.Length > 0)
                {
                    luaScript.Call(func, args);
                }
                else
                {
                    luaScript.Call(func);
                }
            }
            catch (ScriptRuntimeException ex)
            {
                Debug.LogError($"[LuaEngine] Runtime error in {gameObject.name}: {ex.DecoratedMessage}");
            }
        }
    }
}
