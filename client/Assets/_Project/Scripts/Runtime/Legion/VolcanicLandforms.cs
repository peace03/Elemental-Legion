using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    /// <summary>중앙 장애물과 맵 바깥에 굳은 현무암의 층과 무너진 조각을 만든다.</summary>
    internal static class VolcanicLandforms
    {
        private const float Buried = -.13f;
        private const float Tau = 2f * Mathf.PI;

        // XZ 중심과 반폭은 장애물 반경에 대한 비율이다. 북쪽은 계단, 남쪽은 같은 방향의 판층을 이룬다.
        private static readonly (float X, float Z, float Width, float Depth, float Height, float Yaw)[] NorthSlabs =
        {
            (-.24f, .04f, .42f, .36f, .74f, -.20f),
            (-.07f, .38f, .30f, .25f, 1f, .15f),
            (.28f, .16f, .31f, .28f, .76f, -.10f),
            (.14f, -.34f, .36f, .25f, .49f, .13f),
            (-.42f, -.36f, .26f, .22f, .38f, -.34f),
            (.46f, -.18f, .20f, .23f, .47f, .14f),
        };

        private static readonly (float X, float Z, float Width, float Depth, float Height, float Yaw)[] SouthSlabs =
        {
            (-.14f, .26f, .68f, .21f, .68f, .46f),
            (-.05f, .03f, .76f, .22f, .81f, .48f),
            (.11f, -.23f, .62f, .21f, .52f, .52f),
            (.28f, -.46f, .38f, .16f, .31f, .43f),
            (-.38f, -.28f, .32f, .15f, .36f, .47f),
            (-.38f, .54f, .35f, .17f, .43f, .37f),
        };

        /// <summary>월드 단위의 장애물 원 안에서 표시용 메시를 만들며, 호출자가 수명을 관리한다.</summary>
        public static Mesh BuildLandmark(MapObstacle obstacle, bool northern, float heightRatio, int seed)
        {
            var random = new System.Random(unchecked(seed + (northern ? 1103 : 2003)));
            var rock = new LandformMesh(random);
            float radius = obstacle.Radius;
            float height = radius * Mathf.Clamp(heightRatio, .05f, .18f);
            rock.AddApron(radius);
            foreach (var slab in northern ? NorthSlabs : SouthSlabs)
            {
                var center = new Vector2(slab.X, slab.Z) * radius;
                var footprint = new Vector2(slab.Width, slab.Depth) * radius;
                rock.AddSlab(center, footprint, height * slab.Height, slab.Yaw, chipped: true);
            }
            for (int fragment = 0; fragment < 54; fragment++)
            {
                float angle = fragment * Tau / 54 + rock.Range(-.10f, .10f);
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                // 원 바깥 경계는 점차 낮아지는 돌로 이어져 클릭 위치와 막힌 지대를 구별할 수 있다.
                float distance = rock.Range(.48f, .94f);
                float width = Mathf.Min(rock.Range(.022f, .093f), (1 - distance) * .72f);
                var footprint = new Vector2(width, width * rock.Range(.38f, .78f)) * radius;
                float fragmentHeight = height * rock.Range(.055f, .24f) * (1.16f - distance);
                rock.AddSlab(direction * (radius * distance), footprint, fragmentHeight, angle, chipped: false);
            }
            var origin = new Vector3(obstacle.Position.X, 0, obstacle.Position.Y);
            var limit = radius * .999f;
            return rock.Create(northern ? "Northern basalt terraces" : "Southern basalt shelves", point =>
            {
                // 남쪽 판층의 끝도 서버 장애물 원 안에 들어가야 한다.
                float lengthSquared = point.x * point.x + point.z * point.z;
                if (lengthSquared > limit * limit)
                {
                    float scale = limit / Mathf.Sqrt(lengthSquared);
                    point.x *= scale;
                    point.z *= scale;
                }
                return origin + point;
            });
        }

        /// <summary>0(남쪽)부터 반시계 방향으로 지정한 경계 바깥에, 월드 단위 높이와 간격으로 절벽을 만든다.</summary>
        public static Mesh BuildEscarpment(float mapSize, int side, float spacing, float height, int seed)
        {
            if (side < 0 || side > 3) throw new ArgumentOutOfRangeException(nameof(side));
            var rock = new LandformMesh(new System.Random(unchecked(seed + 32719 * (side + 1))));
            int count = Mathf.Max(1, Mathf.CeilToInt(mapSize / Mathf.Clamp(spacing, 14f, 48f)));
            float stride = mapSize / count;
            for (int section = 0; section < count; section++)
            {
                float along = stride * (section + rock.Range(.33f, .67f));
                float slabHeight = height * rock.Range(.51f, 1f);
                float depth = Mathf.Clamp(stride * rock.Range(.15f, .19f), 2.8f, 6.3f);
                var cliff = new Vector2(stride * rock.Range(.54f, .77f), depth);
                AddAtEdge(along, rock.Range(2.4f, 4.7f), cliff, slabHeight, rock.Range(-.071f, .071f), chipped: true);

                var bench = new Vector2(stride * rock.Range(.33f, .58f), depth * rock.Range(.48f, .74f));
                AddAtEdge(along + stride * rock.Range(-.29f, .29f), rock.Range(.8f, 2.3f), bench,
                    slabHeight * rock.Range(.29f, .48f), rock.Range(-.085f, .085f), chipped: false);

                for (int fragment = 0; fragment < 3; fragment++)
                {
                    float width = rock.Range(.48f, 1.72f);
                    var footprint = new Vector2(width, width * rock.Range(.45f, .8f));
                    AddAtEdge(along + stride * rock.Range(-.53f, .53f), rock.Range(.8f, 3.4f), footprint,
                        slabHeight * rock.Range(.034f, .13f), rock.Range(-.6f, .6f), chipped: false);
                }
            }
            return rock.Create("Border basalt escarpment", point => side switch
            {
                0 => point,
                1 => new Vector3(mapSize - point.z, point.y, point.x),
                2 => new Vector3(mapSize - point.x, point.y, mapSize - point.z),
                _ => new Vector3(point.z, point.y, mapSize - point.x),
            });

            void AddAtEdge(float along, float clearance, Vector2 footprint, float top, float angle, bool chipped)
            {
                float reach = Mathf.Abs(Mathf.Sin(angle)) * footprint.x + Mathf.Abs(Mathf.Cos(angle)) * footprint.y;
                rock.AddSlab(new Vector2(along, -clearance - reach), footprint, top, angle, chipped);
            }
        }

        /// <summary>날카로운 바위 모서리를 유지하면서 하나의 렌더링 메시로 면을 모은다.</summary>
        private sealed class LandformMesh
        {
            private static readonly float[] LayerScale = { 1f, .969f, .826f, .793f };
            private static readonly float[] LayerHeight = { 0f, .12f, .88f, 1f };
            private readonly System.Random random;
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<Color32> colors = new();
            private readonly List<int> indices = new();

            public LandformMesh(System.Random random) => this.random = random;
            public float Range(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());

            public void AddApron(float radius)
            {
                const int sides = 32;
                var toe = new Vector3[sides];
                var shoulder = new Vector3[sides];
                for (int side = 0; side < sides; side++)
                {
                    float angle = (side + Range(-.2f, .2f)) * Tau / sides;
                    var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    toe[side] = direction * (radius * Range(.951f, .999f)) + Vector3.up * Buried;
                    shoulder[side] = direction * (radius * Range(.66f, .87f)) + Vector3.up * (radius * Range(.006f, .017f));
                }
                var center = new Vector3(0, radius * .019f, 0);
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides;
                    AddTop(toe[side], shoulder[side], shoulder[next]);
                    AddTop(toe[side], shoulder[next], toe[next]);
                    AddTop(center, shoulder[next], shoulder[side]);
                }
            }

            public void AddSlab(Vector2 center, Vector2 footprint, float height, float yaw, bool chipped)
            {
                int sides = chipped ? 16 : 8;
                var ring = new Vector2[sides];
                var tops = new float[sides];
                float cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
                float phase = Range(-.09f, .09f);
                for (int side = 0; side < sides; side++)
                {
                    float angle = (side + .5f) * Tau / sides + phase + Range(-.065f, .065f);
                    float x = Mathf.Cos(angle), z = Mathf.Sin(angle);
                    float limit = Mathf.Min(1.15f, 1 / Mathf.Max(Mathf.Abs(x), Mathf.Abs(z))) * Range(.83f, .99f);
                    x = Mathf.Clamp(x * limit, -1, 1) * footprint.x;
                    z = Mathf.Clamp(z * limit, -1, 1) * footprint.y;
                    ring[side] = new Vector2(x * cos - z * sin, x * sin + z * cos);
                    tops[side] = height * Range(.87f, 1f);
                }

                var slabTop = new Vector3(center.x, height * .965f, center.y);
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides;
                    byte ember = chipped && Range(0, 1) < .37f ? (byte)Range(82, 225) : (byte)0;
                    for (int layer = 0; layer < LayerScale.Length - 1; layer++)
                    {
                        Vector3 low = Point(side, layer), high = Point(side, layer + 1);
                        Vector3 highNext = Point(next, layer + 1), lowNext = Point(next, layer);
                        AddWall(low, high, highNext, lowNext, layer == 0 ? ember : (byte)0);
                    }
                    AddTop(slabTop, Point(next, 3), Point(side, 3));
                }

                Vector3 Point(int side, int layer)
                {
                    Vector2 point = center + ring[side] * LayerScale[layer];
                    return new Vector3(point.x, Mathf.Lerp(Buried, tops[side], LayerHeight[layer]), point.y);
                }
            }

            private void AddWall(Vector3 low, Vector3 high, Vector3 highNext, Vector3 lowNext, byte ember)
            {
                int first = vertices.Count;
                float width = new Vector2(lowNext.x - low.x, lowNext.z - low.z).magnitude;
                Add(low, new Vector2(0, low.y), ember);
                Add(high, new Vector2(0, high.y), 0);
                Add(highNext, new Vector2(width, highNext.y), 0);
                Add(lowNext, new Vector2(width, lowNext.y), (byte)(ember / 4));
                indices.Add(first);
                indices.Add(first + 1);
                indices.Add(first + 2);
                indices.Add(first);
                indices.Add(first + 2);
                indices.Add(first + 3);
            }

            private void AddTop(Vector3 a, Vector3 b, Vector3 c)
            {
                AddVertex(a);
                AddVertex(b);
                AddVertex(c);

                void AddVertex(Vector3 point)
                {
                    indices.Add(vertices.Count);
                    Add(point, new Vector2(point.x, point.z), 0);
                }
            }

            private void Add(Vector3 position, Vector2 uv, byte ember)
            {
                vertices.Add(position);
                uvs.Add(uv);
                colors.Add(new Color32(ember, 0, 0, 255));
            }

            public Mesh Create(string name, Func<Vector3, Vector3> toWorld)
            {
                for (int index = 0; index < vertices.Count; index++)
                    vertices[index] = toWorld(vertices[index]);
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
