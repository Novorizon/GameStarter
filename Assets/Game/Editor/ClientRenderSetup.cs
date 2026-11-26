using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>生成客户端共用的世界物体材质和精灵材质。</summary>
    public static class ClientRenderSetup
    {
        /// <summary>准备两种世界材质，保存后将它们纳入客户端资源采集。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/Prepare World Materials")]
        public static void Generate()
        {
            EnsureMaterial("WorldLit", "Universal Render Pipeline/Lit");
            EnsureMaterial("WorldSprite", "Sprites/Default");
            AssetDatabase.SaveAssets();
            ClientResourcesSetup.EnsureConfigured();
            Debug.Log("CLIENT_WORLD_MATERIALS_READY");
        }

        /// <summary>创建或更新指定材质并应用基础渲染属性。缺少着色器时停止生成。</summary>
        private static void EnsureMaterial(string name, string shaderName)
        {
            const string directory = "Assets/GameAssets/Common/Rendering";
            Directory.CreateDirectory(directory);
            AssetDatabase.Refresh();
            string path = directory + "/" + name + ".mat";
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException("Required world shader is missing: " + shaderName);
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.color = Color.white;
            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0);
            }

            EditorUtility.SetDirty(material);
        }
    }
}
