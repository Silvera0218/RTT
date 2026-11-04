using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;
using UnityEngine;

namespace Rotation.Battle
{
    // Cached distance fields join cells into regions; only the tiny coverage texture changes during play.
    internal sealed class RotationTargetEdgeEffect : IDisposable
    {
        private const int Grid = 15, Resolution = 180;
        // Keep only immutable CPU data across presenters; no textures or materials outlive their owner.
        private const int GeometryCacheCapacity = 8;
        private sealed class Geometry
        {
            internal RotationCell[] Cells;
            internal byte[] Distances;
            internal Rect Crop;
            internal Vector2 Center, Size;
        }
        private static readonly List<Geometry> geometryCache = new List<Geometry>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearGeometryCache() => geometryCache.Clear();
        private readonly struct Segment
        {
            internal readonly Vector2 Start, Direction;
            internal readonly float LengthSquared;
            internal Segment(RotationOutlineRun run)
            {
                Start = new Vector2(run.Start.x, run.Start.y) * .5f;
                Direction = new Vector2(run.End.x, run.End.y) * .5f - Start;
                LengthSquared = Direction.sqrMagnitude;
            }
        }
        private sealed class Region
        {
            internal string Color;
            internal RotationCell[] Cells;
            internal Texture2D Field, Coverage;
            internal Sprite Sprite;
            internal Material Material;
            internal Vector2 Center, Size;
            internal readonly Color32[] Matches = new Color32[Grid * Grid];
        }
        private readonly List<Region> regions = new List<Region>();
        private RotationColorTarget[] targets = Array.Empty<RotationColorTarget>();
        private Shader shader;
        private bool revealPending;

        internal void Prepare(RotationColorTarget[] current)
        {
            if (!targets.SequenceEqual(current)) Rebuild(current);
        }

        internal void Draw(RotationCellPool pool, RotationColorTarget[] current,
            IReadOnlyDictionary<RotationCell, string> occupants, Vector2 origin, float pitch)
        {
            // New phases can still arrive without a loading screen; keep that path valid.
            Prepare(current);
            if (revealPending)
            {
                foreach (var region in regions) region.Material.SetFloat("_RevealStart", Time.time);
                revealPending = false;
            }
            foreach (var region in regions)
            {
                bool changed = false;
                foreach (var cell in region.Cells)
                {
                    int index = (cell.y + 7) * Grid + cell.x + 7;
                    byte value = occupants.TryGetValue(cell, out var color) && color == region.Color ? (byte)255 : (byte)0;
                    if (region.Matches[index].r == value) continue;
                    region.Matches[index] = new Color32(value, 0, 0, 255); changed = true;
                }
                if (changed) { region.Coverage.SetPixels32(region.Matches); region.Coverage.Apply(false, false); }
                pool.Draw(origin + region.Center * pitch, region.Size * pitch, region.Sprite,
                    RotationScoreFeedback.CellColor(region.Color), material: region.Material);
            }
        }
        private void Rebuild(RotationColorTarget[] current)
        {
            if (current.Length == 0) { Dispose(); return; }
            if (shader == null) shader = Resources.Load<Shader>("UI/RotationTargetEdge");
            if (shader == null) throw new InvalidOperationException("Missing UI/RotationTargetEdge shader.");
            var nextTargets = (RotationColorTarget[])current.Clone();
            var nextRegions = new List<Region>();
            Color32[] pixels = null;
            try
            {
                foreach (var group in current.GroupBy(t => t.color))
                {
                    var positions = group.Select(t => t.Position).ToArray();
                    // Compare the complete geometry, preserving the original group/draw order.
                    var region = regions.Find(candidate => candidate.Color == group.Key && candidate.Cells.SequenceEqual(positions));
                    if (region == null)
                    {
                        region = new Region { Color = group.Key, Cells = positions };
                        nextRegions.Add(region);
                        // Allocate a shared staging buffer only when a region actually needs baking.
                        if (pixels == null) pixels = new Color32[Resolution * Resolution];
                        BuildRegion(region, pixels);
                    }
                    else nextRegions.Add(region);
                }
            }
            catch
            {
                // Keep the previous regions usable if creating a replacement fails.
                foreach (var region in nextRegions) if (!regions.Contains(region)) Release(region);
                throw;
            }
            foreach (var region in regions) if (!nextRegions.Contains(region)) Release(region);
            regions.Clear(); regions.AddRange(nextRegions); targets = nextTargets;
            foreach (var region in regions)
            {
                // Every target change used to recreate all regions. Preserve its coverage reset
                // and reveal timing even when the distance field, sprite and material are reused.
                Array.Clear(region.Matches, 0, region.Matches.Length);
                region.Coverage.SetPixels32(region.Matches); region.Coverage.Apply(false, false);
            }
            // Prewarming must not consume the fade-in while the outline/loading screen is visible.
            revealPending = true;
        }
        private void BuildRegion(Region region, Color32[] pixels)
        {
            Geometry geometry = GetGeometry(region.Cells);
            region.Center = geometry.Center; region.Size = geometry.Size;
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(geometry.Distances[i], 0, 0, 255);
            region.Field = Texture(Resolution, FilterMode.Bilinear, "TargetDistance");
            region.Field.SetPixels32(pixels); region.Field.Apply(false, true);
            region.Coverage = Texture(Grid, FilterMode.Bilinear, "TargetCoverage");
            region.Sprite = Sprite.Create(region.Field, geometry.Crop, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            region.Sprite.hideFlags = HideFlags.HideAndDontSave;
            region.Material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            region.Material.SetTexture("_MatchTex", region.Coverage);
        }
        private static Geometry GetGeometry(RotationCell[] positions)
        {
            // Geometry is independent of colour and cell enumeration order, but keeps absolute grid coordinates.
            var ordered = positions.OrderBy(c => c.x).ThenBy(c => c.y).ToArray();
            for (int i = 0; i < geometryCache.Count; i++)
            {
                Geometry cached = geometryCache[i];
                if (!cached.Cells.SequenceEqual(ordered)) continue;
                geometryCache.RemoveAt(i); geometryCache.Add(cached);
                return cached;
            }
            var cells = new HashSet<RotationCell>(ordered);
            var runs = RotationOutlineGeometry.BuildRuns(ordered);
            var segments = new Segment[runs.Length];
            for (int i = 0; i < runs.Length; i++) segments[i] = new Segment(runs[i]);
            int minX = ordered.Min(c => c.x), maxX = ordered.Max(c => c.x);
            int minY = ordered.Min(c => c.y), maxY = ordered.Max(c => c.y);
            // One cell of padding beyond the silhouette retains the complete halo. UVs remain in the shared grid.
            int texelsPerCell = Resolution / Grid;
            int left = (minX + 6) * texelsPerCell, bottom = (minY + 6) * texelsPerCell;
            int width = (maxX - minX + 3) * texelsPerCell, height = (maxY - minY + 3) * texelsPerCell;
            var geometry = new Geometry
            {
                Cells = ordered, Distances = new byte[Resolution * Resolution],
                Center = new Vector2((minX + maxX) * .5f, (minY + maxY) * .5f),
                Size = new Vector2(maxX - minX + 3, maxY - minY + 3),
                Crop = new Rect(left, bottom, width, height)
            };
            // Bilinear filtering can sample just outside the cropped sprite. Zero encodes deep INSIDE;
            // blending it with the positive padding creates a false zero-distance (glowing) frame.
            // Mark all unbaked texels as far OUTSIDE instead.
            for (int i = 0; i < geometry.Distances.Length; i++) geometry.Distances[i] = 255;
            for (int y = bottom; y < bottom + height; y++)
                for (int x = left; x < left + width; x++)
                {
                    var point = new Vector2((x + .5f) * Grid / Resolution - Grid * .5f,
                        (y + .5f) * Grid / Resolution - Grid * .5f);
                    float distanceSquared = 1;
                    foreach (var segment in segments)
                    {
                        var nearest = segment.Start + segment.Direction * Mathf.Clamp01(
                            Vector2.Dot(point - segment.Start, segment.Direction) / segment.LengthSquared);
                        distanceSquared = Mathf.Min(distanceSquared, (point - nearest).sqrMagnitude);
                    }
                    float distance = Mathf.Sqrt(distanceSquared);
                    if (cells.Contains(new RotationCell(Mathf.FloorToInt(point.x + .5f), Mathf.FloorToInt(point.y + .5f)))) distance = -distance;
                    geometry.Distances[y * Resolution + x] = ((Color32)new Color(distance * .5f + .5f, 0, 0, 1)).r;
                }
            if (geometryCache.Count == GeometryCacheCapacity) geometryCache.RemoveAt(0);
            geometryCache.Add(geometry);
            return geometry;
        }
        private static Texture2D Texture(int size, FilterMode filter, string name)
            => new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            { name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        public void Dispose()
        {
            foreach (var region in regions) Release(region);
            regions.Clear(); targets = Array.Empty<RotationColorTarget>();
            revealPending = false;
        }
        private static void Release(Region region)
        {
            UnityEngine.Object.Destroy(region.Material); UnityEngine.Object.Destroy(region.Sprite);
            UnityEngine.Object.Destroy(region.Field); UnityEngine.Object.Destroy(region.Coverage);
        }
    }
}
