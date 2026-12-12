using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Resource;
using UnityEngine;
using UnityEngine.SceneManagement;
using GameLog = Game.Framework.Logger;
using Object = UnityEngine.Object;

namespace Game
{
    /// <summary>创建独立 Rabbit 展示场景并持有从 YooAsset 实例化的模型引用。</summary>
    public sealed class RabbitShowcase : MonoBehaviour
    {
        private const string ModelAddress = "Common/Rabbit/Mage/Prefab_Rabbit_Mage";
        private const string GroundMaterialAddress = "Common/Rendering/WorldLit";
        private const string SceneName = "RabbitShowcase";

        private GameObject model;
        private Transform pivot;
        private Material groundMaterialAsset;
        private Material groundMaterial;

        /// <summary>加载 Rabbit Mage，并建立相机、灯光和地面。</summary>
        public static async Task<bool> EnterAsync(CancellationToken token = default)
        {
            if (FindFirstObjectByType<RabbitShowcase>() != null)
            {
                return true;
            }

            var instance = await ResourceManager.LoadInstantiateAsync(ModelAddress, token);
            if (instance == null)
            {
                GameLog.Error("Rabbit model is unavailable: " + ModelAddress);
                return false;
            }

            var groundMaterialAsset = await ResourceManager.LoadAssetAsync<Material>(GroundMaterialAddress, token);
            if (groundMaterialAsset == null)
            {
                GameLog.Error("Rabbit ground material is unavailable: " + GroundMaterialAddress);
                ResourceManager.Release(instance);
                Object.Destroy(instance);
                return false;
            }

            if (token.IsCancellationRequested)
            {
                ResourceManager.Release(groundMaterialAsset);
                ResourceManager.Release(instance);
                Object.Destroy(instance);
                return false;
            }

            Scene scene = SceneManager.GetSceneByName(SceneName);
            if (!scene.IsValid())
            {
                scene = SceneManager.CreateScene(SceneName);
            }

            SceneManager.SetActiveScene(scene);
            var root = new GameObject(SceneName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var showcase = root.AddComponent<RabbitShowcase>();
            showcase.Build(instance, groundMaterialAsset, scene);
            GameLog.Info("RABBIT_SHOWCASE_READY");
            return true;
        }

        /// <summary>把模型对齐到地面，并为展示场景创建基础渲染对象。</summary>
        private void Build(GameObject instance, Material materialAsset, Scene scene)
        {
            model = instance;
            groundMaterialAsset = materialAsset;
            SceneManager.MoveGameObjectToScene(instance, scene);
            pivot = new GameObject("RabbitPivot").transform;
            pivot.SetParent(transform, false);
            model.transform.SetParent(pivot, true);

            Bounds bounds = CalculateBounds(model);
            model.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            bounds = CalculateBounds(model);
            float height = Mathf.Max(bounds.size.y, 1);
            Vector3 target = new Vector3(0, height * .52f, 0);

            var cameraObject = new GameObject("RabbitCamera");
            cameraObject.transform.SetParent(transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 34;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .075f, .08f);
            camera.transform.position = target + new Vector3(0, height * .08f, -Mathf.Max(3.2f, height * 1.75f));
            camera.transform.LookAt(target);

            var key = new GameObject("KeyLight").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.type = LightType.Directional;
            key.color = new Color(1, .86f, .68f);
            key.intensity = 1.35f;
            key.transform.rotation = Quaternion.Euler(38, -32, 0);

            var fill = new GameObject("FillLight").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Directional;
            fill.color = new Color(.42f, .68f, 1);
            fill.intensity = .65f;
            fill.transform.rotation = Quaternion.Euler(25, 145, 0);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(transform, false);
            ground.transform.localScale = Vector3.one * Mathf.Max(1.2f, height * .32f);
            groundMaterial = new Material(groundMaterialAsset);
            groundMaterial.color = new Color(.055f, .17f, .12f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;
        }

        /// <summary>持续缓慢旋转模型，让进入场景后的变化清晰可见。</summary>
        private void Update()
        {
            if (pivot != null)
            {
                pivot.Rotate(0, 12 * Time.deltaTime, 0, Space.World);
            }
        }

        /// <summary>计算模型所有 Renderer 的世界空间包围盒。</summary>
        private static Bounds CalculateBounds(GameObject target)
        {
            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return new Bounds(target.transform.position, Vector3.one * 2);
            }

            var bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++)
            {
                bounds.Encapsulate(renderers[index].bounds);
            }

            return bounds;
        }

        /// <summary>场景销毁时归还模型实例持有的 YooAsset 引用。</summary>
        private void OnDestroy()
        {
            if (model != null)
            {
                ResourceManager.Release(model);
                model = null;
            }

            if (groundMaterial != null)
            {
                Object.Destroy(groundMaterial);
                groundMaterial = null;
            }

            if (groundMaterialAsset != null)
            {
                ResourceManager.Release(groundMaterialAsset);
                groundMaterialAsset = null;
            }
        }
    }
}
