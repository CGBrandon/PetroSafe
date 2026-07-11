using UnityEditor;
using UnityEngine;
using System.IO;

#if STARTER_ASSETS_PACKAGES_CHECKED
using Cinemachine;
#endif

namespace StarterAssets
{
    public class CharacterSwapper : EditorWindow
    {
        private const string FbxPath = "Assets/StarterAssets/ThirdPersonController/Scenes/Standard Walk.fbx";
        private const string PrefabPath = "Assets/StarterAssets/ThirdPersonController/Prefabs/PlayerArmature.prefab";

        [MenuItem("Tools/Starter Assets/Swap Character to Standard Walk", false, 20)]
        public static void SwapCharacter()
        {
            // Step 1: Ensure FBX is set to Humanoid and import is correct
            ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"Could not find FBX model at: {FbxPath}");
                EditorUtility.DisplayDialog("Error", $"Could not find FBX model at:\n{FbxPath}", "OK");
                return;
            }

            bool needsReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                needsReimport = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                needsReimport = true;
            }

            if (needsReimport)
            {
                Debug.Log("Configuring FBX rig to Humanoid...");
                importer.SaveAndReimport();
            }

            // Step 2: Load Avatar from the FBX
            Avatar newAvatar = null;
            Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(FbxPath);
            foreach (var asset in allAssets)
            {
                if (asset is Avatar avatar)
                {
                    newAvatar = avatar;
                    break;
                }
            }

            if (newAvatar == null)
            {
                Debug.LogError($"Could not find generated Humanoid Avatar inside FBX at {FbxPath}. Please ensure the FBX has a humanoid-compatible rig.");
                EditorUtility.DisplayDialog("Error", $"Could not find generated Humanoid Avatar inside FBX at:\n{FbxPath}\n\nPlease verify that the FBX file has a humanoid-compatible rig.", "OK");
                return;
            }

            // Step 3: Load Prefab Contents
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (prefabRoot == null)
            {
                Debug.LogError($"Could not load player prefab at: {PrefabPath}");
                EditorUtility.DisplayDialog("Error", $"Could not load player prefab at:\n{PrefabPath}", "OK");
                return;
            }

            try
            {
                // Find existing children to clean up
                Transform geometryOld = prefabRoot.transform.Find("Geometry");
                Transform skeletonOld = prefabRoot.transform.Find("Skeleton");
                Transform mixamoOld = prefabRoot.transform.Find("Standard Walk");

                if (geometryOld != null)
                {
                    DestroyImmediate(geometryOld.gameObject);
                    Debug.Log("Removed old Geometry child.");
                }
                if (skeletonOld != null)
                {
                    DestroyImmediate(skeletonOld.gameObject);
                    Debug.Log("Removed old Skeleton child.");
                }
                if (mixamoOld != null)
                {
                    DestroyImmediate(mixamoOld.gameObject);
                    Debug.Log("Removed existing Standard Walk child.");
                }

                // Load the FBX as GameObject to instantiate its hierarchy
                GameObject fbxModel = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
                if (fbxModel == null)
                {
                    Debug.LogError($"Could not load FBX GameObject at: {FbxPath}");
                    EditorUtility.DisplayDialog("Error", $"Could not load FBX GameObject at:\n{FbxPath}", "OK");
                    return;
                }

                // Instantiate new character model inside prefab
                GameObject newCharacterInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxModel, prefabRoot.transform);
                newCharacterInstance.name = fbxModel.name;
                newCharacterInstance.transform.localPosition = Vector3.zero;
                newCharacterInstance.transform.localRotation = Quaternion.identity;
                newCharacterInstance.transform.localScale = Vector3.one;

                // Configure Animator
                Animator animator = prefabRoot.GetComponent<Animator>();
                if (animator != null)
                {
                    animator.avatar = newAvatar;
                    Debug.Log($"Assigned new Avatar: {newAvatar.name}");
                }
                else
                {
                    Debug.LogWarning("Animator component not found on prefab root.");
                }

                // Save Prefab Contents
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
                Debug.Log($"Successfully swapped character model in prefab {PrefabPath} to {fbxModel.name}!");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            // Step 4: Refresh Asset Database
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Step 5: Update active scene player instance
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (playerPrefab != null)
            {
                UpdateActiveScenePlayer(playerPrefab);
            }

            EditorUtility.DisplayDialog("Character Swap Success", "The character has been successfully swapped to Standard Walk in both the Prefab and the current Scene!", "OK");
        }

        private static void UpdateActiveScenePlayer(GameObject playerPrefab)
        {
            // Find existing player in scene using component name to avoid strict dependency on class compile order
            var controllers = Object.FindObjectsOfType<MonoBehaviour>();
            if (controllers == null || controllers.Length == 0) return;

            foreach (var mono in controllers)
            {
                if (mono != null && mono.GetType().Name == "ThirdPersonController" && mono.CompareTag("Player"))
                {
                    GameObject oldPlayer = mono.gameObject;
                    Vector3 pos = oldPlayer.transform.position;
                    Quaternion rot = oldPlayer.transform.rotation;
                    
                    // Instantiate new prefab
                    GameObject newPlayer = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
                    newPlayer.transform.position = pos;
                    newPlayer.transform.rotation = rot;
                    
                    // Register undo
                    Undo.RegisterCreatedObjectUndo(newPlayer, "Swap Player Model");
                    
                    // Update camera follow
                    UpdateCameraFollow(newPlayer);
                    
                    // Destroy old player
                    Undo.DestroyObjectImmediate(oldPlayer);
                    
                    Debug.Log("Successfully replaced player in the active scene with the updated prefab.");
                    break; // Swap the first one we find
                }
            }
        }

        private static void UpdateCameraFollow(GameObject player)
        {
            Transform cameraRoot = player.transform.Find("PlayerCameraRoot");
            if (cameraRoot == null) return;

            GameObject vcam = GameObject.Find("PlayerFollowCamera");
            if (vcam == null) return;

#if STARTER_ASSETS_PACKAGES_CHECKED
            var virtualCamera = vcam.GetComponent<CinemachineVirtualCamera>();
            if (virtualCamera != null)
            {
                Undo.RecordObject(virtualCamera, "Update Camera Follow Target");
                virtualCamera.Follow = cameraRoot;
                EditorUtility.SetDirty(virtualCamera);
            }
#else
            // Fallback via reflection/serialization if packages checked define is not present
            var component = vcam.GetComponent("CinemachineVirtualCamera");
            if (component != null)
            {
                SerializedObject so = new SerializedObject(component);
                SerializedProperty prop = so.FindProperty("m_Follow");
                if (prop != null)
                {
                    prop.objectReferenceValue = cameraRoot;
                    so.ApplyModifiedProperties();
                }
            }
#endif
        }
    }
}
