using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using Game.Resource;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;

namespace GameStarter.RabbitTest
{
    public sealed class RabbitDemo : MonoBehaviour
    {
        public const string PackageName = "DefaultPackage";
        public const string BaseVersion = "0.0.1";
        public const string RabbitAddress = "Rabbit";
        public const string Showcase = "RabbitShowcase";

        [SerializeField] private string cdnRoot;
        [SerializeField] private Font font;

        private ResourcePackage package;
        private Asset<GameObject> rabbitPrefab;
        private string status = "正在检查资源版本";
        private string resourceVersion;
        private string modelName;
        private string smokeDirectory;
        private float progress;
        private bool downloadVisible;
        private bool ready;
        private bool entering;
        private bool failed;
        private bool progressCaptured;
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;

        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            smokeDirectory = Argument("-rabbit-smoke");
            if (!string.IsNullOrEmpty(smokeDirectory))
            {
                Directory.CreateDirectory(smokeDirectory);
                YooAssetsSettings.YooCachePath = Path.Combine(Path.GetDirectoryName(smokeDirectory), "YooCache");
            }

            string remoteOverride = Argument("-rabbit-cdn");
            string remote = string.IsNullOrWhiteSpace(remoteOverride) ? cdnRoot : remoteOverride;
            yield return Prepare(remote);
            if (failed || package == null)
            {
                yield break;
            }

            ready = true;
            Debug.Log($"RABBIT_LOGIN app={Application.version} resources={resourceVersion}");
            if (!string.IsNullOrEmpty(smokeDirectory))
            {
                yield return Capture("login");
                Enter();
            }
        }

        private IEnumerator Prepare(string remote)
        {
            var download = default(ResourceDownloadProgress);
            var updates = new Progress<ResourceDownloadProgress>(value =>
            {
                download = value;
                downloadVisible = value.TotalBytes > 0;
                progress = value.Fraction;
                status = downloadVisible
                    ? $"下载资源　{value.CompletedBytes / 1048576f:F1} / {value.TotalBytes / 1048576f:F1} MB"
                    : "正在准备资源";
            });
            var parameters = string.IsNullOrWhiteSpace(remote) ? null : YooAssetsSettings.CreateHostPlayModeParameters(remote);
            bool online = parameters != null;
            parameters ??= YooAssetsSettings.CreateOfflinePlayModeParameters();
            var prepare = ResourceManager.InitializeAsync(parameters, destroyCancellationToken);
            while (!prepare.IsCompleted)
            {
                yield return null;
            }

            if (prepare.Status != TaskStatus.RanToCompletion || !prepare.Result)
            {
                Fail("无法初始化测试资源，请重新启动。", prepare.Exception?.ToString() ?? "Resource initialization failed");
                yield break;
            }

            ResourceDownloadResult content = default;
            if (online)
            {
                var downloading = ResourceManager.DownloadAsync(new RemoteDownloadSetting
                {
                    Progress = updates
                }, destroyCancellationToken);
                while (!downloading.IsCompleted)
                {
                    if (downloadVisible && !progressCaptured && progress > 0 && !string.IsNullOrEmpty(smokeDirectory))
                    {
                        progressCaptured = true;
                        yield return Capture("download");
                    }

                    yield return null;
                }

                if (downloading.Status != TaskStatus.RanToCompletion || !downloading.Result.IsReady)
                {
                    Fail("无法读取测试资源，请检查安装后重试。", downloading.Exception?.ToString() ?? downloading.Result.Status.ToString());
                    yield break;
                }

                content = downloading.Result;
            }

            downloadVisible = false;
            resourceVersion = ResourceManager.PackageVersion;
            package = YooAssets.GetPackage(PackageName);
            string source;
            if (online)
            {
                if (content.Status == ResourceDownloadStatus.Downloaded)
                {
                    source = "cdn";
                }
                else
                {
                    source = "cache";
                }
            }
            else
            {
                source = "builtin";
            }
            Debug.Log($"RABBIT_READY source={source} version={resourceVersion} files={download.TotalCount} bytes={download.CompletedBytes}");
        }

        private void Enter()
        {
            if (!entering)
            {
                entering = true;
                StartCoroutine(ShowRabbit());
            }
        }

        private IEnumerator ShowRabbit()
        {
            yield return SceneManager.LoadSceneAsync(Showcase);
            var rabbit = ResourceManager.LoadAssetAsync<GameObject>(RabbitAddress, destroyCancellationToken);
            yield return new WaitUntil(() => rabbit.IsCompleted);
            if (rabbit.Status != TaskStatus.RanToCompletion || rabbit.Result == null)
            {
                Fail("模型加载失败，请重新启动。", rabbit.Exception?.ToString() ?? "No rabbit prefab");
                yield break;
            }

            rabbitPrefab = rabbit.Result;
            GameObject instance = Instantiate(rabbitPrefab.Value);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Fail("模型缺少渲染资源。", instance.name);
                yield break;
            }

            instance.transform.rotation = Quaternion.Euler(0, 195, 0);
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            float scale = 2.5f / size;
            instance.transform.localScale *= scale;
            instance.transform.position = new Vector3(-bounds.center.x * scale, -bounds.min.y * scale, -bounds.center.z * scale);
            Camera camera = Camera.main;
            camera.transform.LookAt(Vector3.up * (bounds.size.y * scale * 0.5f));

            string modelPath = package.GetAssetInfo(RabbitAddress).AssetPath;
            modelName = modelPath.Contains("/Mage/") ? "法师兔" : "战士兔";
            Debug.Log($"RABBIT_MODEL version={resourceVersion} scene={SceneManager.GetActiveScene().name} path={modelPath} renderers={renderers.Length}");
            if (!string.IsNullOrEmpty(smokeDirectory))
            {
                yield return Capture("model");
                Application.Quit();
            }
        }

        private void OnDestroy()
        {
            rabbitPrefab?.Dispose();
        }

        private void Fail(string message, string detail)
        {
            status = message;
            failed = true;
            Debug.LogError("RABBIT_ERROR " + detail);
            if (!string.IsNullOrEmpty(smokeDirectory))
            {
                Application.Quit(1);
            }
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(smokeDirectory, name + ".png"), image.EncodeToPNG());
            Destroy(image);
        }

        private void OnGUI()
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 37, fontStyle = FontStyle.Bold };
                labelStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 17 };
                buttonStyle = new GUIStyle(GUI.skin.button) { font = font, fontSize = 20 };
            }

            float scale = Mathf.Min(Screen.width / 960f, Screen.height / 540f);
            var offset = new Vector3((Screen.width - 960 * scale) / 2, (Screen.height - 540 * scale) / 2);
            GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, Vector3.one * scale);
            if (modelName != null)
            {
                Fill(new Rect(24, 24, 290, 127), new Color(.05f, .09f, .13f, .93f));
                GUI.Label(new Rect(43, 34, 250, 53), modelName, titleStyle);
                GUI.Label(new Rect(43, 89, 245, 30), $"PC {Application.version}  /  资源 {resourceVersion}", labelStyle);
                return;
            }

            Fill(new Rect(218, 132, 524, 277), new Color(.05f, .10f, .15f));
            Fill(new Rect(218, 132, 524, 3), new Color(.25f, .78f, .72f));
            string title = failed ? "启动失败" : ready ? "试玩登录" : downloadVisible ? "资源更新" : "检查更新";
            GUI.Label(new Rect(250, 163, 470, 58), title, titleStyle);
            string subtitle = ready && !failed ? $"PC {Application.version}  /  资源 {resourceVersion}" : status;
            GUI.Label(new Rect(250, 234, 470, 32), subtitle, labelStyle);
            if (downloadVisible)
            {
                Fill(new Rect(251, 290, 458, 13), new Color(.13f, .22f, .28f));
                Fill(new Rect(251, 290, 458 * Mathf.Clamp01(progress), 13), new Color(.25f, .78f, .72f));
                GUI.Label(new Rect(250, 318, 458, 28), $"{progress:P0}", labelStyle);
            }
            if (ready && !failed && !entering && GUI.Button(new Rect(251, 300, 458, 62), "进入场景", buttonStyle))
            {
                Enter();
            }
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        public static string Argument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
