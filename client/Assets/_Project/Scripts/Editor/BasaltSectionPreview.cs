using System;
using System.Collections.Generic;
using System.Linq;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Net;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Editor
{
    /// <summary>접속 중인 전장의 내 본진 앞에 현무암 대표 구간 한 곳을 배치한다.</summary>
    internal static class BasaltSectionPreview
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/PrimordialBasalt.prefab";
        private const string HeightPath = "Assets/_Project/Art/VolcanicMeshes/BasaltFlowStudyHeight.png";
        private const string SectionName = "Basalt section A";

        [MenuItem("Elemental Legion/Art/Preview Basalt Section A")]
        private static void Place()
        {
            var client = UnityEngine.Object.FindAnyObjectByType<ClientBootstrap>();
            if (!Application.isPlaying || client == null || client.State != ConnectionState.Connected || client.CurrentGameplay == null)
                throw new InvalidOperationException("Play에서 전장에 접속한 뒤 실행하세요.");

            var field = client.transform.Find("Battlefield presentation");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var heights = AssetDatabase.LoadAssetAtPath<Texture2D>(HeightPath);
            if (field == null || prefab == null || heights == null || !heights.isReadable)
                throw new InvalidOperationException("전장 지면과 현무암 프리팹, 읽기 가능한 높이 맵을 확인하세요.");

            if (field.Find(SectionName) != null) return;
            var home = client.CurrentGameplay.BasePosition;
            var section = UnityEngine.Object.Instantiate(prefab, field);
            section.name = SectionName;
            // 기준 캡처에서 군단 중심은 본진에서 북쪽으로 19.5m 떨어져 있다.
            section.transform.position = new Vector3(home.X, 0, home.Y + 19.5f);
            var renderers = section.GetComponentsInChildren<MeshRenderer>();
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            var opening = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
            var ground = field.Find("Basalt ground").GetComponent<MeshFilter>().sharedMesh;
            client.GetComponent<ElementalVisuals>().SetPreviewGround(section, heights, opening, -2.5f, 2.5f);
            OpenGround(ground, opening);
            var shards = field.Find("Buried basalt fragments");
            if (shards != null) ClearCoveredShards(shards.GetComponent<MeshFilter>().sharedMesh, opening);
        }

        // 전장 초기화 때 만든 평면에 정확히 맞는 구멍을 내야 낮게 파인 단면까지 보인다.
        private static void OpenGround(Mesh ground, Rect opening)
        {
            var original = ground.vertices;
            var xCuts = original.Select(p => p.x).Concat(new[] { opening.xMin, opening.xMax }).Distinct().OrderBy(x => x).ToArray();
            var zCuts = original.Select(p => p.z).Concat(new[] { opening.yMin, opening.yMax }).Distinct().OrderBy(z => z).ToArray();
            int width = xCuts.Length;
            var points = new Vector3[width * zCuts.Length];
            var uv = new Vector2[points.Length];
            var indices = new List<int>(6 * (width - 1) * (zCuts.Length - 1));
            for (int z = 0; z < zCuts.Length; z++)
            for (int x = 0; x < width; x++)
            {
                int a = z * width + x;
                points[a] = new Vector3(xCuts[x], 0, zCuts[z]);
                uv[a] = new Vector2(xCuts[x], zCuts[z]);
                if (x + 1 == width || z + 1 == zCuts.Length) continue;
                var middle = new Vector2((xCuts[x] + xCuts[x + 1]) * .5f, (zCuts[z] + zCuts[z + 1]) * .5f);
                if (opening.Contains(middle)) continue;
                indices.Add(a); indices.Add(a + width); indices.Add(a + 1);
                indices.Add(a + width); indices.Add(a + width + 1); indices.Add(a + 1);
            }
            ground.Clear();
            ground.vertices = points;
            ground.uv = uv;
            ground.SetTriangles(indices, 0);
            ground.RecalculateNormals();
            ground.RecalculateTangents();
        }

        private static void ClearCoveredShards(Mesh shards, Rect opening)
        {
            var vertices = shards.vertices;
            var triangles = shards.triangles;
            var keep = new List<int>(triangles.Length);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var center = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3;
                if (opening.Contains(new Vector2(center.x, center.z))) continue;
                keep.Add(triangles[i]); keep.Add(triangles[i + 1]); keep.Add(triangles[i + 2]);
            }
            shards.SetTriangles(keep, 0);
        }
    }
}
