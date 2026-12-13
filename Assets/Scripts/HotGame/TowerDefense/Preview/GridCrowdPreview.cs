using System;
using System.Collections.Generic;
using Game.HotUpdate.TowerDefense.Domain;
using UnityEngine;
using UnityEngine.UI;
using GameLog = Game.Framework.Logger;

namespace Game.HotUpdate.TowerDefense.Preview
{
    [DisallowMultipleComponent]
    public sealed class GridCrowdPreview : MonoBehaviour
    {
        private const int MaxUnits = 256;
        private const int BoardTile = 23;
        private const int DetailTile = 39;
        private const int DetailRadius = 4;
        private const int DetailSize = 2 * DetailRadius + 1;
        private const int BoardX = 44;
        private const int BoardY = 151;
        private const int SidebarX = 1100;
        private static readonly Vector2 ReferenceSize = new Vector2(1600, 900);
        private static readonly (int X, int Y) Spawn = (2, 25);
        private static readonly Color32 Background = new Color32(17, 24, 33, 255);
        private static readonly Color32 Title = new Color32(238, 243, 247, 255);
        private static readonly Color32 Muted = new Color32(163, 181, 195, 255);
        private static readonly Color32 Entrance = new Color32(188, 166, 255, 255);
        private static readonly Color32 Target = new Color32(254, 133, 159, 255);
        private static readonly Color32 AtTarget = new Color32(255, 205, 123, 255);
        private static readonly Color32 Unit = new Color32(216, 244, 210, 255);

        [SerializeField] private GridPathfinding algorithm = GridPathfinding.AStar;
        [SerializeField, Range(1, MaxUnits)] private int npcCount = 64;
        [SerializeField, Range(1, 12)] private int grassCost = 3;
        [SerializeField, Range(1, 60)] private int ticksPerSecond = 20;
        [SerializeField, HideInInspector] private TextAsset mapSource;

        private readonly List<UnityEngine.Object> viewAssets = new List<UnityEngine.Object>();
        private readonly List<UnitMarkers> markers = new List<UnitMarkers>();
        private GridNavigationMap map;
        private GridCrowd crowd;
        private HashSet<(int X, int Y)> targetBoundary;
        private (int X, int Y) detailOrigin;
        private GridPathfinding currentAlgorithm;
        private int currentCount;
        private int currentGrassCost;
        private int spawned;
        private int waveLimit;
        private int tick;
        private float elapsed;
        private bool settled;
        private bool entranceBlocked;

        private GameObject view;
        private Font font;
        private Sprite circle;
        private RectTransform board;
        private RectTransform detail;
        private Text modeLabel;
        private Text countLabel;
        private Text targetLabel;
        private Text terrainLabel;
        private Text tickLabel;
        private Text statusLabel;

        private void Awake()
        {
            if (mapSource == null)
            {
                GameLog.Error("The preview requires the Forest Outpost grid asset.");
                enabled = false;
                return;
            }

            string source = mapSource.text;
            currentGrassCost = Mathf.Clamp(grassCost, 1, 12);
            map = GridNavigationMap.Parse(source, currentGrassCost);
            if (!map.IsWalkable(Spawn) || !map.TryGetCell(map.TargetCenter, out var center) || map.TargetBoundary.Count == 0)
            {
                GameLog.Error("The preview requires a walkable entrance and a circular target with a walkable boundary.");
                enabled = false;
                return;
            }

            detailOrigin = (center.X - DetailRadius, center.Y - DetailRadius);
            targetBoundary = new HashSet<(int X, int Y)>(map.TargetBoundary);
            BuildView(source);
            RestartSimulation();
        }

        private void Update()
        {
            int count = Mathf.Clamp(npcCount, 1, MaxUnits);
            if (currentAlgorithm != algorithm || currentCount != count || currentGrassCost != Mathf.Clamp(grassCost, 1, 12))
            {
                RestartSimulation();
            }

            float interval = 1f / Mathf.Clamp(ticksPerSecond, 1, 60);
            elapsed = Mathf.Min(elapsed + Time.unscaledDeltaTime, 4f * interval);
            while (!settled && !entranceBlocked && elapsed >= interval)
            {
                elapsed -= interval;
                Advance();
            }
        }

        [ContextMenu("Restart Simulation")]
        private void RestartSimulation()
        {
            if (!Application.isPlaying || board == null)
            {
                return;
            }

            currentAlgorithm = algorithm;
            currentCount = Mathf.Clamp(npcCount, 1, MaxUnits);
            int cost = Mathf.Clamp(grassCost, 1, 12);
            if (currentGrassCost != cost)
            {
                currentGrassCost = cost;
                map = GridNavigationMap.Parse(mapSource.text, cost);
            }

            crowd = new GridCrowd(map, currentAlgorithm);
            spawned = 0;
            waveLimit = Math.Min(4, currentCount);
            tick = 0;
            elapsed = 0;
            settled = false;
            entranceBlocked = false;
            foreach (var marker in markers)
            {
                marker.Board.gameObject.SetActive(false);
                marker.Detail.gameObject.SetActive(false);
            }

            modeLabel.text = currentAlgorithm == GridPathfinding.AStar ? "A*" : "Flow field";
            terrainLabel.text = $"Road 1   /   Grass {currentGrassCost}";
            RenderUnits(0);
        }

        private void Advance()
        {
            tick++;
            if (spawned < waveLimit && crowd.TryAdd(spawned, Spawn))
            {
                if (spawned == markers.Count)
                {
                    markers.Add(new UnitMarkers(NewMarker(board, circle, 19), NewMarker(detail, circle, 34)));
                }

                spawned++;
            }

            int moved = crowd.Step();
            if (moved == 0 && !crowd.HasPendingSearch)
            {
                if (spawned < waveLimit)
                {
                    entranceBlocked = true;
                }
                else if (waveLimit < currentCount)
                {
                    waveLimit = currentCount;
                }
                else
                {
                    settled = true;
                }
            }

            RenderUnits(moved);
        }

        private void RenderUnits(int moved)
        {
            int arrived = 0;
            for (int id = 0; id < spawned; id++)
            {
                if (!crowd.TryGetPosition(id, out var cell))
                {
                    continue;
                }

                var marker = markers[id];
                bool atTarget = targetBoundary.Contains(cell);
                arrived += atTarget ? 1 : 0;
                Color32 color = atTarget ? AtTarget : Unit;
                marker.Board.gameObject.SetActive(true);
                Place(marker.Board, cell, default, map.Height, BoardTile, color);

                bool visibleInDetail = (uint)(cell.X - detailOrigin.X) < DetailSize && (uint)(cell.Y - detailOrigin.Y) < DetailSize;
                marker.Detail.gameObject.SetActive(visibleInDetail);
                if (visibleInDetail)
                {
                    Place(marker.Detail, cell, detailOrigin, DetailSize, DetailTile, color);
                }
            }

            countLabel.text = $"{spawned} / {currentCount} NPCs";
            targetLabel.text = $"At boundary {arrived}/{targetBoundary.Count}";
            tickLabel.text = $"Tick {tick}    Moving {moved}";
            statusLabel.text = entranceBlocked ? "Entrance blocked" : settled ? "Settled" : waveLimit < currentCount ? "First wave" : "Units arriving";
        }

        private void BuildView(string source)
        {
            view = new GameObject("Preview View");
            view.transform.SetParent(transform, false);
            var camera = new GameObject("Preview Camera").AddComponent<Camera>();
            camera.transform.SetParent(view.transform, false);
            camera.transform.localPosition = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.orthographic = true;
            camera.allowHDR = false;
            camera.allowMSAA = false;

            var canvas = new GameObject("Preview Canvas", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
            canvas.transform.SetParent(view.transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            canvas.pixelPerfect = true;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var root = (RectTransform)new GameObject("Layout", typeof(RectTransform)).transform;
            root.SetParent(canvas.transform, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.sizeDelta = ReferenceSize;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            string[] lines = source.Replace("\r", "").Split('\n');
            int rowsStart = Array.IndexOf(lines, "rows north-to-south") + 1;
            var rows = new string[map.Height];
            Array.Copy(lines, rowsStart, rows, 0, rows.Length);

            Label(root, "NPC Navigation Preview", BoardX, 31, 980, 60, 45, Title);
            Label(root, "Forest Outpost  /  Single entrance  /  One NPC per cell", BoardX + 2, 94, 980, 29, 21, Muted);
            modeLabel = Label(root, "", SidebarX, 43, 420, 54, 38, Title);
            board = NewBoard(root, rows, default, map.Width, map.Height, BoardTile, BoardX, BoardY);
            Label(root, "TARGET AREA", SidebarX, 119, 420, 27, 17, Muted);
            detail = NewBoard(root, rows, detailOrigin, DetailSize, DetailSize, DetailTile, SidebarX, BoardY);

            circle = MakeMarker(false);
            var diamond = MakeMarker(true);
            var targetOutline = MakeTargetOutline();
            Place(NewMarker(board, diamond, 23), Spawn, default, map.Height, BoardTile, Entrance);
            DrawTarget(board, targetOutline, default, map.Height, BoardTile);
            DrawTarget(detail, targetOutline, detailOrigin, DetailSize, DetailTile);

            countLabel = Label(root, "", SidebarX, 532, 420, 57, 39, Title);
            targetLabel = Label(root, "", SidebarX, 598, 420, 40, 25, Title);
            tickLabel = Label(root, "", SidebarX, 652, 420, 34, 21, Muted);
            statusLabel = Label(root, "", SidebarX, 693, 420, 34, 21, Muted);
            terrainLabel = Label(root, "", SidebarX, 750, 420, 28, 20, Muted);
            Label(root, "Entrance", SidebarX, 807, 110, 28, 20, Entrance);
            Label(root, "Target", SidebarX + 123, 807, 100, 28, 20, Target);
            Label(root, "At boundary", SidebarX + 220, 807, 150, 28, 20, AtTarget);
        }

        private RectTransform NewBoard(Transform parent, string[] rows, (int X, int Y) origin, int columns, int height, int tile, int x, int y)
        {
            int width = columns * tile;
            int pixelHeight = height * tile;
            var pixels = new Color32[width * pixelHeight];
            for (int py = 0; py < pixelHeight; py++)
            {
                for (int px = 0; px < width; px++)
                {
                    int cellX = origin.X + px / tile;
                    int cellY = origin.Y + py / tile;
                    char symbol = (uint)cellX < map.Width && (uint)cellY < map.Height ? rows[map.Height - 1 - cellY][cellX] : '#';
                    pixels[py * width + px] = px % tile == 0 || py % tile == 0 ? new Color32(28, 46, 47, 255) : TerrainColor(symbol);
                }
            }

            var texture = new Texture2D(width, pixelHeight, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            viewAssets.Add(texture);
            var image = Element<RawImage>(parent, "Terrain", x, y, width, pixelHeight);
            image.texture = texture;
            return image.rectTransform;
        }

        private static Color32 TerrainColor(char symbol) => symbol switch
        {
            '#' => new Color32(22, 34, 42, 255),
            '.' or 'S' => new Color32(65, 90, 76, 255),
            '~' => new Color32(30, 62, 86, 255),
            '^' => new Color32(75, 68, 64, 255),
            '*' => new Color32(32, 53, 50, 255),
            'B' => new Color32(94, 66, 70, 255),
            _ => new Color32(41, 73, 64, 255)
        };

        private Sprite MakeMarker(bool diamond)
        {
            const int size = 40;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 19.5f;
                    float dy = y - 19.5f;
                    float radius = diamond ? Mathf.Abs(dx) + Mathf.Abs(dy) : Mathf.Sqrt(dx * dx + dy * dy);
                    pixels[y * size + x] = radius < 16 ? new Color32(255, 255, 255, 255)
                        : radius < 19 ? new Color32(68, 68, 68, 255) : new Color32(0, 0, 0, 0);
                }
            }

            return MakeSprite(size, pixels);
        }

        private Sprite MakeTargetOutline()
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 63.5f;
                    float dy = y - 63.5f;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);
                    pixels[y * size + x] = new Color32(255, 255, 255, radius > 63.5f ? (byte)0 : radius > 60.5f ? (byte)255 : (byte)32);
                }
            }

            return MakeSprite(size, pixels);
        }

        private void DrawTarget(Transform parent, Sprite sprite, (int X, int Y) origin, int height, int tile)
        {
            float radius = map.TargetRadius / (float)map.CellSize;
            float x = (map.TargetCenter.X - map.Origin.X) / (float)map.CellSize - origin.X;
            float y = height - ((map.TargetCenter.Y - map.Origin.Y) / (float)map.CellSize - origin.Y);
            int diameter = Mathf.RoundToInt(2 * radius * tile);
            int left = Mathf.RoundToInt((x - radius) * tile);
            int top = Mathf.RoundToInt((y - radius) * tile);
            var marker = Element<Image>(parent, "Target area", left, top, diameter, diameter);
            marker.sprite = sprite;
            marker.color = Target;
        }

        private Sprite MakeSprite(int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            viewAssets.Add(sprite);
            viewAssets.Add(texture);
            return sprite;
        }

        private Text Label(Transform parent, string value, int x, int y, int width, int height, int size, Color color)
        {
            var label = Element<Text>(parent, "Label", x, y, width, height);
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.color = color;
            return label;
        }

        private static Image NewMarker(Transform parent, Sprite sprite, int size)
        {
            var marker = Element<Image>(parent, "Marker", 0, 0, size, size);
            marker.sprite = sprite;
            return marker;
        }

        private static void Place(Image marker, (int X, int Y) cell, (int X, int Y) origin, int height, int tile, Color color)
        {
            var rect = marker.rectTransform;
            float x = (cell.X - origin.X + 0.5f) * tile - rect.sizeDelta.x * 0.5f;
            float y = (height - (cell.Y - origin.Y) - 0.5f) * tile - rect.sizeDelta.y * 0.5f;
            rect.anchoredPosition = new Vector2(x, -y);
            marker.color = color;
        }

        private static T Element<T>(Transform parent, string name, int x, int y, int width, int height) where T : Graphic
        {
            var graphic = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            var rect = graphic.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            graphic.raycastTarget = false;
            return graphic;
        }

        private void OnDestroy()
        {
            if (view != null)
            {
                Destroy(view);
            }

            foreach (var asset in viewAssets)
            {
                Destroy(asset);
            }
        }

        private readonly struct UnitMarkers
        {
            internal readonly Image Board;
            internal readonly Image Detail;

            internal UnitMarkers(Image board, Image detail)
            {
                Board = board;
                Detail = detail;
            }
        }
    }
}
