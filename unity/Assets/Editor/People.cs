using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrcRl.Show;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace FrcRl.EditorTools
{
    enum Pose { Standing, Driving, Sitting }

    /// <summary>
    /// The audience and the people around the field, made from Microsoft Rocketbox avatars.
    /// The audience is posed ahead of time, so thousands of people cost little. People near the field move for real.
    /// </summary>
    [NoAutoStaticsCleanup] // reloaded on every build
    static class People
    {
        const string Art = "Assets/Art/People/", Pictures = Art + "Textures/";
        const int Cells = 8;

        /// <summary>Everyone with team shirts. Only these stand near the field.</summary>
        public static readonly string[] Team = { "Male_Adult_16", "Female_Adult_01", "Male_Adult_10", "Male_Adult_06", "Female_Adult_08", "Male_Adult_17", "Female_Adult_13", "Male_Adult_09", "Female_Adult_17", "Male_Adult_20" };

        [Serializable] class Catalog { public Entry[] looks; }
        [Serializable] class Entry { public string person, shirt; public int head, hair, body; }

        static readonly Dictionary<string, GameObject> bodies = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Motion> motions = new Dictionary<string, Motion>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        static Entry[] looks;

        static bool Female(string person) => person.StartsWith("Female");

        // ---- Files ----

        public static void Prepare()
        {
            foreach (GameObject b in bodies.Values) if (b) Object.DestroyImmediate(b);
            bodies.Clear(); motions.Clear(); materials.Clear(); clips.Clear();
            foreach (string file in Directory.GetFiles(Art, "*.fbx", SearchOption.AllDirectories))
            {
                var m = (ModelImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
                if (m.userData == "ready 2") continue;
                bool motion = file.Contains("Animations");
                m.materialImportMode = motion ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportStandard; // only for the part names
                m.importAnimation = motion;
                m.animationType = motion ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.Legacy;
                m.isReadable = true;
                m.importBlendShapes = m.importCameras = m.importLights = false;
                m.userData = "ready 2";
                m.SaveAndReimport();
            }
            foreach (string file in Directory.GetFiles(Pictures))
            {
                if (file.EndsWith(".meta") || !(AssetImporter.GetAtPath(file) is TextureImporter t) || t.userData == "ready") continue;
                bool normal = file.Contains("_Normal"), hair = file.Contains("hair") || file.Contains("Audience");
                t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                t.sRGBTexture = !normal;
                t.wrapMode = TextureWrapMode.Clamp;
                t.anisoLevel = 4;
                t.maxTextureSize = 4096;
                t.textureCompression = TextureImporterCompression.CompressedHQ;
                t.alphaIsTransparency = hair;
                t.mipMapsPreserveCoverage = hair;
                t.alphaTestReferenceValue = 0.4f;
                t.userData = "ready";
                t.SaveAndReimport();
            }
            looks = JsonUtility.FromJson<Catalog>(File.ReadAllText(Art + "people.json")).looks;
        }

        public static void CleanUp()
        {
            foreach (GameObject b in bodies.Values) if (b) Object.DestroyImmediate(b);
            bodies.Clear();
        }

        // ---- Posing ----

        /// <summary>One recorded movement, read as turns per bone.</summary>
        class Motion
        {
            public readonly Dictionary<string, AnimationCurve[]> turns = new Dictionary<string, AnimationCurve[]>();
            public readonly AnimationCurve[] move = new AnimationCurve[3];
            public readonly float length, height;

            public Motion(string file)
            {
                string path = $"{Art}Animations/{file}.fbx";
                AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
                length = clip.length;
                height = file.Contains("sit") ? (file[0] == 'f' ? 0.92f : 0.90f) : AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.Find("Bip01").localPosition.y;
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                {
                    string bone = b.path.Substring(b.path.LastIndexOf('/') + 1);
                    int axis = "xyzw".IndexOf(b.propertyName[b.propertyName.Length - 1]);
                    if (b.propertyName.StartsWith("m_LocalRotation"))
                    {
                        if (!turns.TryGetValue(bone, out var four)) turns[bone] = four = new AnimationCurve[4];
                        four[axis] = AnimationUtility.GetEditorCurve(clip, b);
                    }
                    else if (bone == "Bip01" && b.propertyName.StartsWith("m_LocalPosition")) move[axis] = AnimationUtility.GetEditorCurve(clip, b);
                }
            }

            public Quaternion Turn(string bone, float t)
            {
                AnimationCurve[] c = turns[bone];
                return new Quaternion(c[0].Evaluate(t), c[1].Evaluate(t), c[2].Evaluate(t), c[3].Evaluate(t)).normalized;
            }

            public Vector3 Move(float t) => new Vector3(move[0].Evaluate(t), move[1].Evaluate(t), move[2].Evaluate(t));
        }

        static Motion Get(string person, string name)
        {
            string file = (Female(person) ? "f_" : "m_") + name;
            return motions.TryGetValue(file, out Motion m) ? m : motions[file] = new Motion(file);
        }

        static GameObject Body(string person)
        {
            if (bodies.TryGetValue(person, out GameObject b) && b) return b;
            b = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"{Art}{person}.fbx"));
            b.name = person;
            b.hideFlags = HideFlags.DontSave;
            b.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            b.SetActive(true);
            return bodies[person] = b;
        }

        static bool UpperBody(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name == "Bip01 Spine1") return true;
            return false;
        }

        /// <summary>Puts a body into a pose. The upper body can follow a different movement, such as clapping in a seat.</summary>
        static void Place(GameObject body, Motion whole, float time, Motion upper = null, float upperTime = 0f)
        {
            foreach (Transform bone in body.GetComponentsInChildren<Transform>())
            {
                bool above = upper != null && UpperBody(bone);
                Motion m = above ? upper : whole;
                if (m.turns.ContainsKey(bone.name)) bone.localRotation = m.Turn(bone.name, above ? upperTime : time);
                if (bone.name == "Bip01") bone.localPosition = whole.Move(time);
            }
        }

        static Transform Bone(GameObject body, string name) => body.GetComponentsInChildren<Transform>().First(t => t.name == name);

        /// <summary>Holds both hands together in front of the body, as if gripping a game controller.</summary>
        static Vector3 HoldController(GameObject body)
        {
            Vector3 left = Bone(body, "Bip01 L UpperArm").position, right = Bone(body, "Bip01 R UpperArm").position;
            Vector3 across = (left - right).normalized, ahead = Vector3.Cross(across, Vector3.up).normalized;
            if (ahead.z < 0f) ahead = -ahead;
            Vector3 grip = (left + right) * 0.5f + ahead * 0.27f + Vector3.down * 0.29f;
            foreach (string s in new[] { "L", "R" })
            {
                Transform upper = Bone(body, $"Bip01 {s} UpperArm"), lower = Bone(body, $"Bip01 {s} Forearm"), hand = Bone(body, $"Bip01 {s} Hand");
                Vector3 outward = s == "L" ? across : -across, goal = grip + outward * 0.085f - ahead * 0.07f;
                float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, hand.position);
                Vector3 line = goal - upper.position;
                float d = Mathf.Min(line.magnitude, (a + b) * 0.995f);
                line.Normalize();
                float along = (a * a - b * b + d * d) / (2f * d), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
                Vector3 bend = Vector3.ProjectOnPlane(Vector3.down + outward * 0.45f - ahead * 0.35f, line).normalized;
                Vector3 elbow = upper.position + line * along + bend * off;
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, goal - lower.position) * lower.rotation;
                hand.localRotation = Quaternion.Slerp(hand.localRotation, Quaternion.identity, 0.6f);
            }
            return grip;
        }

        /// <summary>Which picture each part of the mesh uses: body, head or hair. The order differs between people.</summary>
        static string[] Parts(string person) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{Art}{person}.fbx").GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials
                .Select(m => m.name.Contains("body") ? "body" : m.name.Contains("head") ? "head" : "hair").ToArray();

        // ---- Audience ----

        /// <summary>Poses in the order the crowd expects them: sitting, clapping in the seat, on their feet.</summary>
        static readonly (string whole, float at, string upper, float upperAt)[] frames =
        {
            ("sit_chair_breathe_01", 1.0f, null, 0f), ("sit_chair_breathe_01", 7.0f, null, 0f),
            ("sit_chair_breathe_01", 1.0f, "claphands_01", 2.00f), ("sit_chair_breathe_01", 1.0f, "claphands_01", 2.10f), ("sit_chair_breathe_01", 1.0f, "claphands_01", 2.20f),
            ("cheer_01", 2.0f, null, 0f), ("cheer_01", 2.25f, null, 0f), ("cheer_04", 2.0f, null, 0f), ("cheer_04", 2.3f, null, 0f),
        };

        /// <summary>Everyone who can sit in the stands, posed and simplified.</summary>
        public static Crowd.Look[] Audience(out Material material)
        {
            material = new Material(Shader.Find("HDRP/Lit")) { name = "Audience", enableInstancing = true };
            material.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Pictures + "Audience_Color.png"));
            material.SetFloat("_Smoothness", 0.22f);
            material.SetFloat("_AlphaCutoffEnable", 1f);
            material.SetFloat("_AlphaCutoff", 0.4f);
            HDMaterial.ValidateMaterial(material);
            AssetDatabase.CreateAsset(material, SceneBuilder.Generated + "/Materials/Audience.mat");

            var made = new List<Crowd.Look>();
            foreach (var person in looks.GroupBy(l => l.person))
            {
                GameObject body = Body(person.Key);
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                int[] near = Simplify(person.Key, skin.sharedMesh, 1300, 1300, true), far = Simplify(person.Key, skin.sharedMesh, 380, 800, false);
                Debug.Log($"People: {person.Key} ({string.Join(", ", Parts(person.Key))}) {skin.sharedMesh.triangles.Length / 3} triangles, near {near.Length / 3}, far {far.Length / 3}");
                var shapes = frames.Select(f =>
                {
                    Place(body, Get(person.Key, f.whole), f.at, f.upper == null ? null : Get(person.Key, f.upper), f.upperAt);
                    return Bake(body, skin, f.whole.StartsWith("sit"));
                }).ToArray();
                foreach (Entry look in person)
                    made.Add(new Crowd.Look
                    {
                        side = look.shirt == "blue" ? 1 : look.shirt == "red" ? 2 : 0,
                        near = shapes.Select((s, i) => Pick(s, near, skin.sharedMesh, look, $"{look.person} {look.shirt} near {i}")).ToArray(),
                        far = shapes.Select((s, i) => Pick(s, far, skin.sharedMesh, look, $"{look.person} {look.shirt} far {i}")).ToArray(),
                    });
            }
            return made.ToArray();
        }

        /// <summary>The posed mesh with feet at the origin, facing +Z.</summary>
        static Mesh Bake(GameObject body, SkinnedMeshRenderer skin, bool seated)
        {
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            Vector3 feet = (Bone(body, "Bip01 L Foot").position + Bone(body, "Bip01 R Foot").position) * 0.5f;
            Matrix4x4 m = skin.transform.localToWorldMatrix;
            Vector3[] v = mesh.vertices, n = mesh.normals;
            float low = float.MaxValue;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = m.MultiplyPoint3x4(v[i]);
                n[i] = m.MultiplyVector(n[i]).normalized;
                low = Mathf.Min(low, v[i].y);
            }
            for (int i = 0; i < v.Length; i++) v[i] -= new Vector3(feet.x, low, feet.z);
            mesh.vertices = v;
            mesh.normals = n;
            return mesh;
        }

        /// <summary>
        /// Corner list with about this many triangles for body and head. Works on the resting shape, so every
        /// pose can share it. From far away the hair painted on the head is enough.
        /// </summary>
        static int[] Simplify(string person, Mesh source, int body, int head, bool hair)
        {
            string[] parts = Parts(person);
            var result = new List<int>();
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] corners = source.GetTriangles(s);
                if (parts[s] == "hair") { if (hair) result.AddRange(corners); continue; }
                if (parts[s] == "head") corners = WithoutMouth(corners, source.uv);
                result.AddRange(Simplify(source, corners, parts[s] == "body" ? body : head));
            }
            return result.ToArray();
        }

        /// <summary>Teeth and tongue would poke through a simplified face. They sit in the lower left of the picture.</summary>
        static int[] WithoutMouth(int[] corners, Vector2[] uv)
        {
            var kept = new List<int>();
            for (int i = 0; i < corners.Length; i += 3)
            {
                Vector2 at = (uv[corners[i]] + uv[corners[i + 1]] + uv[corners[i + 2]]) / 3f;
                if (at.x < 0.20f && at.y < 0.33f || at.x < 0.15f && at.y < 0.43f) continue;
                for (int c = 0; c < 3; c++) kept.Add(corners[i + c]);
            }
            return kept.ToArray();
        }

        static IEnumerable<int> Simplify(Mesh source, int[] corners, int goal)
        {
            var part = new Mesh { indexFormat = IndexFormat.UInt32, vertices = source.vertices, normals = source.normals, uv = source.uv };
            part.triangles = corners;
            MeshLodUtility.GenerateMeshLods(part, -1);
            MeshLodRange best = part.GetLods(0).OrderBy(s => Mathf.Abs(Mathf.Log(s.indexCount / 3f / goal))).First();
            int[] result;
            using (Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(part))
            {
                NativeArray<uint> all = data[0].GetIndexData<uint>();
                result = Enumerable.Range((int)best.indexStart, (int)best.indexCount).Select(i => (int)all[i]).ToArray();
            }
            Object.DestroyImmediate(part);
            return result;
        }

        /// <summary>Keeps only the corners in use and points them at this person's squares of the shared texture.</summary>
        static Mesh Pick(Mesh shape, int[] corners, Mesh source, Entry look, string name)
        {
            var part = new int[source.vertexCount];
            for (int s = 0; s < source.subMeshCount; s++)
                foreach (int i in source.GetTriangles(s)) part[i] = s;
            int[] cell = Parts(look.person).Select(p => p == "body" ? look.body : p == "head" ? look.head : look.hair).ToArray();
            Vector3[] v = shape.vertices, n = shape.normals;
            Vector2[] u = source.uv;
            var place = new Dictionary<int, int>();
            var points = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>();
            var triangles = new int[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                int c = corners[i];
                if (!place.TryGetValue(c, out int to))
                {
                    place[c] = to = points.Count;
                    points.Add(v[c]);
                    normals.Add(n[c]);
                    int square = Mathf.Max(0, cell[part[c]]);
                    const float edge = 0.004f;
                    float x = Mathf.Clamp(Mathf.Repeat(u[c].x, 1.0001f), edge, 1f - edge), y = Mathf.Clamp(Mathf.Repeat(u[c].y, 1.0001f), edge, 1f - edge);
                    uvs.Add(new Vector2((square % Cells + x) / Cells, 1f - (square / Cells + 1f - y) / Cells));
                }
                triangles[i] = to;
            }
            var mesh = new Mesh();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.triangles = triangles;
            Mesh small = SmallMesh.Pack(mesh);
            small.name = name;
            small.RecalculateBounds();
            MeshUtility.Optimize(small);
            Object.DestroyImmediate(mesh);
            return SceneBuilder.Keep(small);
        }

        // ---- People near the field ----

        static Material Skin(string person, string part, string picture)
        {
            string key = $"{person} {picture}";
            if (materials.TryGetValue(key, out Material m)) return m;
            m = new Material(Shader.Find("HDRP/Lit")) { name = key, enableInstancing = true };
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Pictures}{key}_Color.{(part == "hair" ? "png" : "jpg")}"));
            m.SetFloat("_Smoothness", part == "head" ? 0.38f : part == "hair" ? 0.35f : 0.24f);
            if (part == "hair")
            {
                m.SetFloat("_AlphaCutoffEnable", 1f);
                m.SetFloat("_AlphaCutoff", 0.4f);
                m.SetFloat("_DoubleSidedEnable", 1f);
            }
            else m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Pictures}{person} {part}_Normal.jpg"));
            HDMaterial.ValidateMaterial(m);
            AssetDatabase.CreateAsset(m, $"{SceneBuilder.Generated}/Materials/{key}.mat");
            return materials[key] = m;
        }

        /// <summary>Adds one moving person with their feet at a spot.</summary>
        public static GameObject Add(Transform parent, string person, string shirt, Pose pose, Vector3 feet, float yaw, float size, float start)
        {
            GameObject body = Body(person);
            Motion whole = Get(person, pose == Pose.Sitting ? "sit_chair_breathe_01" : Female(person) ? "idle_neutral_02" : "idle_neutral_01");
            Place(body, whole, 0f);
            Vector3 grip = pose == Pose.Driving ? HoldController(body) : Vector3.zero;
            AnimationClip clip = Clip(person, pose, body, whole);

            GameObject go = Object.Instantiate(body);
            go.name = person;
            go.hideFlags = HideFlags.None;
            foreach (Transform t in go.GetComponentsInChildren<Transform>()) t.gameObject.hideFlags = HideFlags.None;
            foreach (Component c in go.GetComponents<Component>()) if (!(c is Transform)) Object.DestroyImmediate(c);
            var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMaterials = Parts(person).Select(p => Skin(person, p, p == "body" ? $"body {shirt}" : p)).ToArray();
            skin.quality = SkinQuality.Bone4;
            skin.updateWhenOffscreen = false;
            if (pose == Pose.Driving)
            {
                var pad = new PartBuilder("Controller");
                pad.Box(Look.Black, Vector3.zero, new Vector3(0.10f, 0.032f, 0.065f), null, 0.012f);
                foreach (float s in new[] { -1f, 1f }) pad.Box(Look.Black, new Vector3(s * 0.058f, -0.006f, -0.018f), new Vector3(0.036f, 0.034f, 0.085f), Quaternion.Euler(0f, s * -14f, 0f), 0.014f);
                Transform held = pad.Build(go.transform, "Controller", false).transform;
                held.SetPositionAndRotation(grip, Quaternion.Euler(-22f, 0f, 0f));
                held.SetParent(Bone(go, "Bip01 Spine2"), true);
            }
            Vector3 stand = (Bone(go, "Bip01 L Foot").position + Bone(go, "Bip01 R Foot").position) * 0.5f;
            var holder = new GameObject(person).transform;
            holder.SetParent(parent, false);
            holder.SetLocalPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
            holder.localScale = Vector3.one * size;
            go.transform.SetParent(holder, false);
            go.transform.localPosition = new Vector3(-stand.x, 0f, -stand.z);
            var player = go.AddComponent<Animation>();
            player.playAutomatically = false;
            player.cullingType = AnimationCullingType.BasedOnRenderers;
            player.AddClip(clip, clip.name);
            player.clip = clip;
            go.AddComponent<Idler>().Configure(player, start);
            return holder.gameObject;
        }

        /// <summary>A looping clip with only the bones that really move, shared by everyone of the same build.</summary>
        static AnimationClip Clip(string person, Pose pose, GameObject body, Motion whole)
        {
            string name = $"{(Female(person) ? "Woman" : "Man")} {pose.ToString().ToLower()}";
            if (clips.TryGetValue(name, out AnimationClip made)) return made;
            var clip = new AnimationClip { name = name, legacy = true, wrapMode = WrapMode.Loop, frameRate = 30f };
            const float step = 0.2f;
            int keys = Mathf.CeilToInt(whole.length / step);
            foreach (Transform bone in body.GetComponentsInChildren<Transform>())
            {
                if (!whole.turns.ContainsKey(bone.name)) continue;
                string path = AnimationUtility.CalculateTransformPath(bone, body.transform);
                bool held = pose == Pose.Driving && (bone.name.Contains("UpperArm") || bone.name.Contains("Forearm") || bone.name.Contains("Hand") || bone.name.Contains("Finger"));
                var turns = new Quaternion[keys + 1];
                float most = 0f;
                for (int i = 0; i <= keys; i++)
                {
                    turns[i] = held ? bone.localRotation : whole.Turn(bone.name, i == keys ? 0f : whole.length * i / keys);
                    if (i > 0 && Quaternion.Dot(turns[i], turns[i - 1]) < 0f) turns[i] = new Quaternion(-turns[i].x, -turns[i].y, -turns[i].z, -turns[i].w);
                    most = Mathf.Max(most, Quaternion.Angle(turns[0], turns[i]));
                }
                bool still = most < 0.4f;
                for (int axis = 0; axis < 4; axis++)
                {
                    int a = axis;
                    clip.SetCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[a], still ? AnimationCurve.Constant(0f, whole.length, turns[0][a]) : Smooth(turns.Select(q => q[a]).ToArray(), whole.length));
                }
                if (bone.name != "Bip01") continue;
                for (int axis = 0; axis < 3; axis++)
                {
                    int a = axis;
                    clip.SetCurve(path, typeof(Transform), "m_LocalPosition." + "xyz"[a], Smooth(Enumerable.Range(0, keys + 1).Select(i => whole.Move(i == keys ? 0f : whole.length * i / keys)[a]).ToArray(), whole.length));
                }
            }
            clip.EnsureQuaternionContinuity();
            AssetDatabase.CreateAsset(clip, $"{SceneBuilder.Generated}/People/{name}.anim");
            return clips[name] = clip;
        }

        static AnimationCurve Smooth(float[] values, float length)
        {
            var curve = new AnimationCurve(values.Select((v, i) => new Keyframe(length * i / (values.Length - 1), v)).ToArray());
            for (int i = 0; i < values.Length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }
    }
}
