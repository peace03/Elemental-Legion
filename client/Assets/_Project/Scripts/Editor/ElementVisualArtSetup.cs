using System;
using System.Collections.Generic;
using System.IO;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Editor
{
    /// <summary>14종의 표현 메시와 기존 재질·프로필만 갱신한다. 씬과 프리팹은 변경하지 않는다.</summary>
    public static partial class ElementVisualArtSetup
    {
        public const string MeshFolder = "Assets/_Project/Meshes/Elements";
        private const string ReflectionPath="Assets/_Project/Art/Surfaces/studio_small_08/studio_small_08_1k.hdr";
        private static readonly Color[] Primary = {
            new Color(.06f,.38f,.64f), new Color(1,.24f,.025f), new Color(.68f,.88f,.98f),
            new Color(.16f,.2f,.24f), new Color(.57f,.78f,.87f), new Color(.76f,.78f,.77f),
            new Color(.26f,.1f,.72f), new Color(1,.82f,.48f), new Color(.45f,.16f,.74f),
            new Color(.3f,.26f,.25f), new Color(.008f,.006f,.013f), new Color(.65f,.61f,.53f),
            new Color(.42f,.47f,.51f), new Color(.12f,.45f,.22f)
        };
        private static readonly Color[] Secondary = {
            new Color(.48f,.94f,1), new Color(1,.77f,.18f), new Color(.83f,.9f,.92f),
            new Color(.42f,.47f,.52f), new Color(.75f,.95f,1), new Color(.55f,.58f,.57f),
            new Color(.9f,.55f,1.3f), new Color(1,.95f,.66f), new Color(.9f,.65f,1.2f),
            new Color(.1f,.96f,.072f), new Color(.9f,.7f,1.1f), new Color(.92f,.83f,.61f),
            new Color(.42f,.57f,1), new Color(1,.604f,.104f)
        };

        /// <summary>기존 자산 참조를 유지하면서 시안용 메시와 표현 기본값을 저장한다. Play 중에는 호출할 수 없다.</summary>
        [MenuItem("Elemental Legion/Configure Element Visual Art")]
        public static void Configure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Play 중에는 원소 자산을 구성하지 않습니다.");
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            if (data == null) throw new InvalidOperationException("공유 원소 데이터를 찾을 수 없습니다.");
            var rules = new GameRules(new GameDataDocument(data.text));
            var profiles = new ElementArtProfile[rules.Elements.Count];
            var materials = new Material[profiles.Length];
            var matterShader=Shader.Find("ElementalLegion/ElementMatterParticles");
            if(matterShader==null||ShaderUtil.ShaderHasError(matterShader))throw new InvalidOperationException("불·연기 플립북 셰이더를 먼저 확인하세요.");
            // 누락된 필수 참조 때문에 일부 자산만 갱신되는 일을 먼저 막는다.
            for (int index = 0; index < profiles.Length; index++)
            {
                string id = rules.Elements[index].Id;
                profiles[index] = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset");
                materials[index] = AssetDatabase.LoadAssetAtPath<Material>(M3SceneSetup.MaterialFolder + "/" + id + ".mat");
                var profile = profiles[index];
                if (profile == null || materials[index] == null || profile.Body != materials[index] ||
                    profile.ElementId != id || profile.Style < 0 || profile.Style >= Primary.Length)
                    throw new InvalidOperationException("원소 프로필과 몸체 재질 연결을 먼저 확인하세요: " + id);
                if (materials[index].shader == null || materials[index].shader.name != "ElementalLegion/ElementBody" || ShaderUtil.ShaderHasError(materials[index].shader))
                    throw new InvalidOperationException("원소 셰이더 컴파일을 먼저 확인하세요: " + id);
            }
            Directory.CreateDirectory(MeshFolder);
            AssetDatabase.Refresh();
            PrepareSurfaceImports();
            for (int index = 0; index < profiles.Length; index++)
            {
                var profile = profiles[index];
                int style = profile.Style;
                Mesh mesh=SaveMesh(BuildMesh(profile.ElementId,style),MeshFolder+"/"+profile.ElementId+".asset");
                Mesh fragment=SaveMesh(BuildFragment(profile.ElementId,style),MeshFolder+"/"+profile.ElementId+"-debris.asset");
                var material = materials[index];
                material.SetColor("_BaseColor", Primary[style]);
                material.SetColor("_SecondColor", Secondary[style]);
                material.SetFloat("_Element", style);
                material.SetFloat("_Flow", style == 1 || style == 6 ? 1.35f : .85f);
                ConfigureSurface(material,style);
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
                var serialized = new SerializedObject(profile);
                // Blender로 만든 FBX가 있는 원소(물·바람·얼음·대지·빛·결정·붕괴·암흑물질·중력·자기장·생명)는 생성 메시로 덮지 않는다.
                Mesh battle = AuthoredMesh(profile.ElementId, "Battle");
                serialized.FindProperty("mesh").objectReferenceValue = battle != null ? battle : mesh;
                serialized.FindProperty("detailMesh").objectReferenceValue = AuthoredMesh(profile.ElementId, "Detail");
                serialized.FindProperty("fragmentMesh").objectReferenceValue = fragment;
                serialized.FindProperty("solidUnitBody").objectReferenceValue = style is 5 or 9 or 13
                    ? ConfigureSolidUnitBody(profile.ElementId, material) : null;
                serialized.FindProperty("particleBody").boolValue = style is 1 or 3;
                if(style==2)serialized.FindProperty("unitBodyOverride").objectReferenceValue=ConfigureWindLiveBody();
                ConfigurePhaseOneLiveBody(style);
                ConfigurePhaseTwoLiveBody(style);
                ConfigurePhaseThreeLiveBody(style);
                SortDepthWritingLiveBody(profile.ElementId);
                serialized.FindProperty("tint").colorValue = style switch
                {
                    0 => new Color(.72f,.95f,1.1f), 1 => Color.white, 2 => new Color(.8f,.92f,1), 3 => new Color(.68f,.7f,.73f),
                    9 => new Color(.4f,1,.28f), 11 => new Color(.9f,.95f,1), 13 => new Color(1,.78f,.3f),
                    5 => new Color(.62f,.44f,.28f),
                    _ => Color.Lerp(Primary[style],Secondary[style],.55f)
                };
                Set(serialized, "hoverAmplitude", style == 5 ? .03f : .06f);
                Set(serialized, "motionFrequency", style == 6 ? 3.5f : 1.7f);
                Set(serialized, "spinSpeed", style==1||style==3?4:style==2||style==7||style==10||style==11?24:9);
                Set(serialized, "pulseAmplitude", style == 10 ? .035f : .06f);
                Set(serialized, "attackRecoil", .18f);
                Set(serialized, "attackDuration", .22f);
                Set(serialized, "projectileSpeed", style == 6 || style == 7 ? 32 : 24);
                serialized.FindProperty("bodyParticleCount").intValue = style switch { 0 => 14, 1 or 3 => 24, 2 => 20, 6 or 9 => 12, 13 => 10, _ => 8 };
                Set(serialized, "deformationPadding", .18f);
                // 3D 회오리(2)는 늘이면 깔때기가 납작해지므로 거의 늘이지 않고 상단 지연으로 이동을 보여 준다.
                // 빛(7)도 .2: 1.15면 가로가 .46배로 눌려 광구가 납작해지고 코로나·궤도 리본이 찌그러졌다(2차 반려 수정 8.7절).
                Set(serialized, "movementStretch",style==2||style==7?.2f:style==1||style==3?1.15f:.65f);
                Set(serialized, "particleTrailLength",style==0||style==1||style==3||style==7?1.5f:.55f);
                Set(serialized, "bodyParticleSize", style switch { 1 => 1.45f, 2 => 1, 3 => 1.5f, 7 => .5f, 9 => .8f, 13 => .9f, _ => .85f });
                Set(serialized, "bodyParticleOpacity", style switch { 0 => .9f, 1 => .94f, 2 => .45f, 3 => .94f, 9 => .6f, 13 => .85f, _ => .7f });
                serialized.FindProperty("particleColumns").intValue=style==1?16:style==3||style==2?8:1;
                serialized.FindProperty("particleRows").intValue=style==1?4:style==3||style==2?8:1;
                Set(serialized,"particleAspect",style==1?.5f:1);
                if(style==1||style==2||style==3||style==0||style==7||style==10||style==11)
                {
                    string texture=style==1?"Assets/_Project/Art/Elements/Fire/Flame02_16x4.png":style==2?"Assets/_Project/Art/Elements/Smoke/WispySmoke03b_8x8.png":style==3?"Assets/_Project/Art/Elements/Smoke/WispySmoke03_8x8.png":"Assets/UnityTechnologies/ParticlePack/EffectExamples/Legacy Particles/Textures/WaterDropParticle.tif";
                    if(style==1||style==2||style==3||style==7||style==10||style==11)
                    {
                        var particle=profile.Particles;
                        particle.shader=matterShader;
                        bool glow=style==7||style==10||style==11;
                        particle.SetFloat("_Element",glow?7:style);
                        particle.SetColor("_BaseColor",style==1?new Color(1,.12f,.008f):style==7?new Color(1.8f,1.4f,.65f):style==10?new Color(1.3f,.7f,.28f):style==11?new Color(.8f,.9f,1.05f):style==2?new Color(.541f,.847f,1):new Color(.176f,.196f,.22f));
                        particle.SetColor("_SecondColor",style==1?new Color(1,.83f,.28f):style==7?new Color(2.8f,2.5f,1.8f):style==10?new Color(2.1f,1.45f,.65f):style==11?new Color(1.1f,1.2f,1.3f):style==2?new Color(.918f,.969f,1):new Color(.7f,.73f,.76f));
                        particle.SetFloat("_EmissionStrength",style==1?1.7f:style==7?2.4f:style==10?1.6f:style==11?1.2f:0);
                        particle.SetFloat("_Density",style==1?2.1f:style==2?.8f:glow?1:2.15f);
                        particle.SetFloat("_SoftDepth",.24f);
                        particle.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        particle.SetFloat("_DstBlend",(float)(style==1||glow?UnityEngine.Rendering.BlendMode.One:UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                        particle.SetTexture("_NormalMap",style==3||style==2?RequiredTexture("Assets/UnityTechnologies/ParticlePack/EffectExamples/Fire & Explosion Effects/Textures/SmokePuffNormal.tif"):null);
                        particle.renderQueue=3000;particle.enableInstancing=true;
                    }
                    profile.Particles.SetTexture("_BaseMap",RequiredTexture(texture));
                    if(style==2)ConfigureWindMotes();
                    EditorUtility.SetDirty(profile.Particles);
                    AssetDatabase.SaveAssetIfDirty(profile.Particles);
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(fragment);
                AssetDatabase.SaveAssetIfDirty(material);
                AssetDatabase.SaveAssetIfDirty(profile);
            }
        }

        private static Material ConfigureSolidUnitBody(string id, Material source)
        {
            string path = M3SceneSetup.MaterialFolder + "/" + id + "SolidBody.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source) { name = id + "SolidBody" };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = source.shader;
                material.CopyPropertiesFromMaterial(source);
            }

            // 일반 고체의 뒷면이 앞면을 덮지 않게 하고 유령 재질은 투명으로 유지한다.
            material.SetFloat("_DepthWrite", 1);
            // 붕괴 고체 본체도 살아 있는 본체와 같은 녹슨 암석 색 역광을 받는다.
            material.SetFloat("_BacklightAlbedoMix", id == "decay" ? .8f : 0);
            material.SetOverrideTag("RenderType", "Opaque");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static void Set(SerializedObject target, string field, float value) => target.FindProperty(field).floatValue = value;

        private static Mesh SaveMesh(Mesh generated,string path)
        {
            try
            {
                Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(mesh==null)
                {
                    mesh=generated;AssetDatabase.CreateAsset(mesh,path);generated=null;
                }
                else
                {
                    // CopySerialized만 쓰면 CPU 채널과 GPU 버퍼의 형상이 달라질 수 있다.
                    mesh.Clear();mesh.indexFormat=generated.indexFormat;
                    mesh.vertices=generated.vertices;mesh.normals=generated.normals;mesh.tangents=generated.tangents;
                    mesh.uv=generated.uv;mesh.colors=generated.colors;mesh.triangles=generated.triangles;
                    mesh.bounds=generated.bounds;mesh.name=generated.name;
                    mesh.UploadMeshData(false);EditorUtility.SetDirty(mesh);
                }
                return mesh;
            }
            finally{if(generated!=null)UnityEngine.Object.DestroyImmediate(generated);}
        }

        private static void PrepareSurfaceImports()
        {
            foreach(string id in new[]{"rock_08","mossy_rock"})
            {
                foreach(string kind in new[]{"diff","nor_gl","rough"})
                {
                    string path=SurfacePath(id,kind);
                    var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                    if(importer==null)throw new InvalidOperationException("표면 자료가 없습니다: "+path);
                    var type=kind=="nor_gl"?TextureImporterType.NormalMap:TextureImporterType.Default;
                    bool srgb=kind=="diff";
                    if(importer.textureType!=type||importer.sRGBTexture!=srgb||importer.flipGreenChannel)
                    {
                        importer.textureType=type;importer.sRGBTexture=srgb;importer.flipGreenChannel=false;
                        importer.SaveAndReimport();
                    }
                }
            }
            var reflection=AssetImporter.GetAtPath(ReflectionPath) as TextureImporter;
            if(reflection==null)throw new InvalidOperationException("원소 반사 자료가 없습니다: "+ReflectionPath);
            var settings=new TextureImporterSettings();reflection.ReadTextureSettings(settings);
            var platform=reflection.GetDefaultPlatformTextureSettings();
            if(settings.textureShape!=TextureImporterShape.TextureCube||settings.cubemapConvolution!=TextureImporterCubemapConvolution.Specular||
                !settings.mipmapEnabled||settings.sRGBTexture||platform.format!=TextureImporterFormat.RGBAHalf)
            {
                settings.textureShape=TextureImporterShape.TextureCube;settings.generateCubemap=TextureImporterGenerateCubemap.AutoCubemap;
                settings.cubemapConvolution=TextureImporterCubemapConvolution.Specular;settings.seamlessCubemap=true;
                settings.mipmapEnabled=true;settings.sRGBTexture=false;reflection.SetTextureSettings(settings);
                platform.format=TextureImporterFormat.RGBAHalf;platform.maxTextureSize=256;reflection.SetPlatformTextureSettings(platform);
                reflection.textureCompression=TextureImporterCompression.Uncompressed;
                reflection.SaveAndReimport();
            }
        }

        private static string SurfacePath(string id,string kind)=>"Assets/_Project/Art/Surfaces/"+id+"/"+id+"_"+kind+"_1k.jpg";
        private static Texture RequiredTexture(string path)=>AssetDatabase.LoadAssetAtPath<Texture>(path)??throw new InvalidOperationException("표현 텍스처가 없습니다: "+path);

        private static void ConfigureSurface(Material material,int style)
        {
            bool stone=style==5||style==8||style==9||style==11||style==13;
            string surface=style==13?"mossy_rock":"rock_08";
            material.SetTexture("_SurfaceTex",stone?RequiredTexture(SurfacePath(surface,"diff")):null);
            material.SetTexture("_RoughnessTex",stone?RequiredTexture(SurfacePath(surface,"rough")):null);
            material.SetTexture("_NormalMap",stone||style==12?RequiredTexture(SurfacePath(surface,"nor_gl")):
                style==0||style==4?RequiredTexture("Assets/UnityTechnologies/ParticlePack/EffectExamples/Water Effects/Textures/WaterNormal.tif"):null);
            material.SetFloat("_SurfaceScale",style==13?1.6f:style==0?2.2f:style==4?3.6f:style==5?2.3f:1.4f);
            material.SetFloat("_SurfaceExposure", style switch { 5 => 1.85f, 11 => 1.65f, 9 or 13 => 1.35f, _ => 1 });
            material.SetFloat("_SurfaceSaturation",style==5?.12f:1);
            material.SetFloat("_NormalStrength",style==0?.43f:style==4?.12f:style==8?.045f:style==5?1.15f:style==12?.22f:.85f);
            material.SetFloat("_Roughness",style==0?.06f:style==4?.12f:style==8?.065f:style==12?.22f:.92f);
            material.SetFloat("_Metallic",style==12?.88f:0);
            material.SetFloat("_Transmission",style==0?.52f:style==4?.42f:style==8?.5f:0);
            material.SetFloat("_Absorption",style==0?.85f:style==4?1.05f:style==8?1.6f:.7f);
            material.SetFloat("_AmbientFill",style==10?0:style==13?.45f:style==5?.6f:style==0?.4f:.32f);
            material.SetFloat("_SurfaceReflection",style==0?.55f:style==4?.32f:style==8?.42f:.08f);
            material.SetFloat("_EmissionStrength", style switch { 6 or 7 => 1.7f, 10 => 2.2f, 11 => 2.3f, 9 or 12 => 1.2f, _ => .8f });
            material.SetFloat("_CoreOpacity",style==1?.3f:style==3?.16f:style==2?.5f:style==0?.82f:style==4?.92f:style==8?.9f:1);
            material.SetFloat("_DeformationStrength",style==0?1.2f:style==4||style==5||style==8||style==9||style==12?.35f:1);
            material.SetFloat("_FoamStrength",style==0?.58f:0);
            material.SetFloat("_Opacity",1);
            material.SetFloat("_Distortion",style==0?.026f:style==4?.021f:.008f);
            bool reflective=style==0||style==4||style==8||style==12;
            var reflection=reflective?AssetDatabase.LoadAssetAtPath<Cubemap>(ReflectionPath):null;
            if(reflective&&reflection==null)throw new InvalidOperationException("HDR 반사를 Cubemap으로 임포트하지 못했습니다.");
            material.SetTexture("_ReflectionCube",reflection);
            material.SetFloat("_ReflectionStrength",style==0?.55f:style==12?.5f:style==8?.6f:reflective?.35f:0);
            material.SetFloat("_ReflectionMipCount",reflection!=null?reflection.mipmapCount-1:0);
            if(style==9||style==13)ConfigureFlowerAndFracture(material,style==13);
            if(style==5)ConfigureEarth(material);
        }

        // 대지 윗면은 마른 갈색 흙(Poly Haven brown_mud_dry, CC0), 옆면은 흙 단면(excavated_soil_wall, CC0)을 쓴다. 고체 본체 재질이 이 값을 복사한다.
        private static void ConfigureEarth(Material material)
        {
            const string prefix="Assets/_Project/Art/Elements/Earth/brown_mud_dry_";
            material.SetTexture("_SurfaceTex",RequiredTexture(prefix+"diff_1k.jpg"));
            material.SetTexture("_NormalMap",RequiredTexture(prefix+"nor_gl_1k.jpg"));
            material.SetTexture("_RoughnessTex",RequiredTexture(prefix+"rough_1k.jpg"));
            // Phase 3 rev4: 절벽 옆면은 실제 파낸 흙벽 사진(Poly Haven excavated_soil_wall, CC0)을 트라이플래너 X·Z 투영에 쓴다.
            material.SetTexture("_EarthSideTex",RequiredTexture("Assets/_Project/Art/Elements/Earth/excavated_soil_wall_diff_1k.jpg"));
            material.SetTexture("_EarthSideNormal",RequiredTexture("Assets/_Project/Art/Elements/Earth/excavated_soil_wall_nor_gl_1k.jpg"));
            material.SetColor("_BaseColor",new Color(.9f,.66f,.44f));
            material.SetColor("_SecondColor",new Color(.88f,.7f,.46f));
            material.SetFloat("_BodyRealism",1);
            material.SetFloat("_SurfaceScale",1.5f);
            material.SetFloat("_SurfaceExposure",1f);
            material.SetFloat("_SurfaceSaturation",1);
            material.SetFloat("_NormalStrength",1f);
            material.SetFloat("_Roughness",1f);
            material.SetFloat("_AmbientFill",.22f);
            material.SetFloat("_ReadabilityFill",.05f);
        }

        private static Material LiveBodyMaterial(string name)=>
            AssetDatabase.LoadAssetAtPath<Material>(M3SceneSetup.MaterialFolder+"/LiveBodies/"+name+".mat")
            ??throw new InvalidOperationException("살아 있는 본체 재질이 없습니다: "+name);

        // 살아 있는 바람의 주 본체는 WindBattle/Detail.fbx 3D 회오리다. 유령·시설은 wind.mat을 그대로 쓴다.
        private static Material ConfigureWindLiveBody()
        {
            Material material=LiveBodyMaterial("windLiveBody");
            material.SetTexture("_NoiseTex",RequiredTexture("Assets/_Project/Art/Elements/Wind/WindFlowNoise.png"));
            // Phase 3 오너 확정: 은백 #D9E6EA + 저채도 민트 하이라이트 #A8E6D2.
            material.SetColor("_BaseColor",new Color(.851f,.902f,.918f));
            material.SetColor("_SecondColor",new Color(.659f,.902f,.824f));
            material.SetFloat("_Element",2);
            material.SetFloat("_BodyRealism",1);
            material.SetFloat("_DepthWrite",0);
            material.SetFloat("_CoreOpacity",1);
            // Phase 3 rev: 최소·전투 줌에서도 어두운 우주 위로 또렷하도록 은백 밝기를 1.6에서 2.0으로 올린다.
            material.SetFloat("_EmissionStrength",2f);
            material.SetFloat("_Flow",1);
            material.SetFloat("_AmbientFill",0);
            material.SetFloat("_ReadabilityFill",0);
            material.SetFloat("_SurfaceReflection",0);
            material.SetFloat("_Roughness",.9f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        // Phase 1 긴급 복원값(Docs/Plans/2026-12-02-elements-aaa-visual-overhaul.md 3.1·3.2).
        // 결정: 시안 역광 오염 차단, 모암의 스튜디오 반사 제거, 황록을 강하게 흡수하는 자수정 스펙트럼.
        // 붕괴: 바깥 껍질이 칠흑으로 죽지 않게 보조광을 올리고 역광을 녹슨 암석 색으로 바꾼다.
        private static void ConfigurePhaseOneLiveBody(int style)
        {
            if(style!=8&&style!=9)return;
            Material material=LiveBodyMaterial(style==8?"crystalLiveBody":"decayLiveBody");
            if(style==8)
            {
                material.SetFloat("_BacklightAlbedoMix",.85f);
                material.SetFloat("_ReflectionStrength",0);
                material.SetVector("_CrystalSigma",new Vector4(2.6f,7.5f,2.2f,0));
            }
            else
            {
                material.SetFloat("_BacklightAlbedoMix",.8f);
                material.SetFloat("_ReadabilityFill",.2f);
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // Phase 2 3D 본체(Docs/Plans/2026-12-02-elements-aaa-visual-overhaul.md 3.3~3.9). 살아 있는 본체 재질만 바꾼다.
        // 물: 청록 #0E8FA3. 대지: 무발광 층리 대지섬을 공용 키라이트로 세우고 역광에 흙색을 섞는다.
        // 자기장: 불투명 크롬(금속성 1·거칠기 .2) + 공용 키라이트. 빛·암흑물질·중력은 셰이더가 직접 빛을 계산해 값을 바꾸지 않는다.
        // 붕괴(반려 수정 8.6절): 바깥 탄화 현무암이 납작한 회색 판이 아니라 입체 암석으로 보이게 공용 키라이트와 노멀을 키운다.
        private static void ConfigurePhaseTwoLiveBody(int style)
        {
            if(style!=0&&style!=5&&style!=9&&style!=12)return;
            Material material=LiveBodyMaterial(style switch{0=>"waterLiveBody",5=>"earthLiveBody",9=>"decayLiveBody",_=>"magnetismLiveBody"});
            if(style==9)
            {
                // 고른 보조광(.2)은 키라이트 명암을 지워 회색 판처럼 보이게 해 낮춘다(1단계 값 .2를 덮어쓴다).
                // 2차 반려 수정: 시안보다 약간 밝게 뜨던 암회색을 소폭 눌러 균열 발광 대비를 살린다
                // (보조광 .1 → .08, 환경 보조광 .14 → .11, 키라이트 1.3 유지로 밝은 면 명암은 지킨다).
                material.SetFloat("_KeyLightGain",1.3f);
                material.SetFloat("_ReadabilityFill",.08f);
                material.SetFloat("_AmbientFill",.11f);
                material.SetFloat("_NormalStrength",1.5f);
            }
            else if(style==0)
                material.SetColor("_BaseColor",new Color(.055f,.561f,.639f));
            else if(style==5)
            {
                material.SetFloat("_BacklightAlbedoMix",.7f);
                material.SetFloat("_ReadabilityFill",.2f);
                material.SetFloat("_KeyLightGain",1);
                // Phase 2 폴리시: 갈라진 흙 노멀을 키워 32px 전투 줌에서도 토양 결이 남는다.
                material.SetFloat("_NormalStrength",1.6f);
                // Phase 3 rev2: 물체 공간 트라이플래너 반복(매크로 균열·지층 결 1.4/m, 근접 마이크로 입자 5.5/m).
                material.SetVector("_TriplanarScale",new Vector4(1.4f,5.5f,0,0));
            }
            else
            {
                material.SetFloat("_Metallic",1);
                material.SetFloat("_Roughness",.2f);
                material.SetFloat("_KeyLightGain",1);
                material.SetFloat("_DepthWrite",1);
                material.SetOverrideTag("RenderType","Opaque");
                material.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Geometry;
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // Phase 3 rev4 정렬 수정(계획서 9.10절): 원소 본체는 원소마다 한 번의 인스턴싱 묶음으로, 입자는 원소 층마다 한 입자 계로 그려진다.
        // 반투명 큐(3000)는 묶음 경계 중심의 카메라 거리로만 정렬되므로, 여러 유닛이 섞인 전장에서는 뒤에 있는 결정이 앞의 연기보다
        // 나중에 그려져 덮을 수 있다. 깊이를 쓰는 반투명 본체(결정·얼음·물)를 Transparent-50(2950)으로 먼저 그리면, 깊이를 쓰지 않는
        // 부피 원소(연기·불·바람 본체와 모든 본체 입자, 3000)가 그 깊이로 앞뒤를 화소마다 판정해 앞에 있을 때만 덮는다.
        internal const int DepthWritingTransparentQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent-50;
        private static void SortDepthWritingLiveBody(string id)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(M3SceneSetup.MaterialFolder+"/LiveBodies/"+id+"LiveBody.mat");
            if(material==null||material.renderQueue<=(int)UnityEngine.Rendering.RenderQueue.GeometryLast||material.GetFloat("_DepthWrite")<.5f)return;
            material.renderQueue=DepthWritingTransparentQueue;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // Phase 3 양호·보강 대상(Docs/Plans/2026-12-02-elements-aaa-visual-overhaul.md 4절·9절). 살아 있는 본체·입자 재질만 바꾼다.
        // 얼음: 빙청 #87D1EB(결정 자수정과 색상 차 ≥ 70°). 생명: 황금 꽃술 #FFC34A.
        // 불: 미리 곱한 알파로 불꽃은 가산, 심지 아래 그을음은 배경을 가린다. 연기: Cloud02·WispySmoke03·WispySmoke03b 시차 3층.
        // 번개는 오너 결정 2(현재 색감 유지)에 따라 재질을 바꾸지 않는다.
        private static void ConfigurePhaseThreeLiveBody(int style)
        {
            Material material;
            if(style==4)
            {
                material=LiveBodyMaterial("iceLiveBody");
                material.SetColor("_BaseColor",new Color(.53f,.82f,.92f));
                // Phase 3 rev: 빅뱅 역광·광파에 연동한 패싯 반짝임 배율.
                material.SetFloat("_IceBurstGlint",1);
            }
            else if(style==13)
            {
                material=LiveBodyMaterial("lifeLiveBody");
                material.SetColor("_SecondColor",new Color(1,.765f,.29f));
            }
            else if(style==1)
            {
                material=LiveBodyMaterial("fireLiveParticles");
                material.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.One);
                material.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            else if(style==3)
            {
                material=LiveBodyMaterial("smokeLiveParticles");
                material.SetTexture("_BaseMap",RequiredTexture("Assets/_Project/Art/Elements/Smoke/WispySmoke03_8x8.png"));
                material.SetTexture("_BaseMap2",RequiredTexture("Assets/_Project/Art/Elements/Smoke/Cloud02_8x8.png"));
                material.SetTexture("_BaseMap3",RequiredTexture("Assets/_Project/Art/Elements/Smoke/WispySmoke03b_8x8.png"));
                material.SetFloat("_EmissionStrength",0);
            }
            else return;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // 깔때기 바깥을 도는 보조 입자는 은은한 가산 광점이다(Phase 3: 은백·민트 바람색).
        private static void ConfigureWindMotes()
        {
            Material material=LiveBodyMaterial("windLiveParticles");
            material.SetColor("_BaseColor",new Color(.66f,.88f,.82f));
            material.SetColor("_SecondColor",new Color(.88f,.94f,.93f));
            material.SetFloat("_Element",7);
            material.SetFloat("_EmissionStrength",1);
            material.SetFloat("_Density",.8f);
            material.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.One);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        // 생명(꽃)은 Leaf001, 붕괴(파쇄암)는 rust_coarse_01을 쓴다. 고체 본체 재질이 이 값을 복사한다.
        private static void ConfigureFlowerAndFracture(Material material,bool flower)
        {
            string prefix=flower?"Assets/_Project/Art/Elements/Life/Leaf001_1K-JPG_":"Assets/_Project/Art/Elements/Decay/rust_coarse_01_";
            material.SetTexture("_SurfaceTex",RequiredTexture(prefix+(flower?"Color.jpg":"diff_1k.jpg")));
            material.SetTexture("_NormalMap",RequiredTexture(prefix+(flower?"NormalGL.jpg":"nor_gl_1k.jpg")));
            material.SetTexture("_RoughnessTex",RequiredTexture(prefix+(flower?"Roughness.jpg":"rough_1k.jpg")));
            material.SetFloat("_SurfaceScale",flower?1:1.4f);
            material.SetFloat("_SurfaceExposure",flower?1.35f:1.1f);
            material.SetFloat("_NormalStrength",flower?.75f:1);
            material.SetFloat("_Roughness",flower?.85f:1);
            material.SetFloat("_AmbientFill",flower?.42f:.14f);
            material.SetFloat("_ReadabilityFill",flower?.14f:.04f);
            material.SetFloat("_EmissionStrength",1);
            material.SetFloat("_DeformationStrength",1);
        }

        private static Mesh AuthoredMesh(string id,string lod)
        {
            // dark_matter → DarkMatter: 밑줄로 나눈 단어마다 첫 글자를 대문자로 바꿔 붙인다.
            string name=string.Concat(Array.ConvertAll(id.Split('_'),word=>char.ToUpperInvariant(word[0])+word.Substring(1)));
            return AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/"+name+"/"+name+lod+".fbx");
        }

        private static Vector3 Orbit(float angle,float radius,float y) => new Vector3(Mathf.Cos(angle)*radius,y,Mathf.Sin(angle)*radius);
        /// <summary>작은 형상들을 인스턴싱용 메시 하나로 결합한다.</summary>
        private sealed partial class Shape
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<int> indices = new List<int>();

            private void Vertex(Vector3 point,Vector2 uv,float accent,float phase)
            {
                vertices.Add(point);uvs.Add(uv);colors.Add(new Color(accent,Mathf.Repeat(phase,1),0,1));
            }
            private void Triangle(int a,int b,int c)
            {
                if(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).sqrMagnitude<1e-14f) return;
                indices.Add(a);indices.Add(b);indices.Add(c);
            }
            private void Grid(int start,int rows,int columns)
            {
                for(int y=0;y<rows;y++) for(int x=0;x<columns;x++)
                {
                    int a=start+y*(columns+1)+x,b=a+columns+1;
                    Triangle(a,a+1,b);Triangle(a+1,b+1,b);
                }
            }
            private void Surface(Func<float,float,Vector3> point,int columns,int rows,float accent,float phase)
            {
                int start=vertices.Count;
                for(int y=0;y<=rows;y++) for(int x=0;x<=columns;x++) Vertex(point(x/(float)columns,y/(float)rows),new Vector2(x/(float)columns,y/(float)rows),accent,phase);
                Grid(start,rows,columns);
            }
            public void Tube(Func<float,Vector3> path,Func<float,float> radius,int segments,int sides,float accent,float aspect=1)
            {
                int start=vertices.Count;
                for(int j=0;j<=segments;j++)
                {
                    float t=j/(float)segments;
                    Vector3 center=path(t), tangent=(path(Mathf.Min(1,t+.002f))-path(Mathf.Max(0,t-.002f))).normalized;
                    Vector3 axis=Vector3.Cross(tangent,Mathf.Abs(tangent.y)<.95f?Vector3.up:Vector3.right).normalized;
                    Vector3 other=Vector3.Cross(tangent,axis);
                    for(int k=0;k<=sides;k++)
                    {
                        float a=k*Mathf.PI*2/sides;
                        Vertex(center+(axis*Mathf.Cos(a)+other*Mathf.Sin(a)*aspect)*radius(t),new Vector2(t,k/(float)sides),accent,accent);
                    }
                }
                Grid(start,segments,sides);
            }
            private void Face(Vector3 a,Vector3 b,Vector3 c,float accent,float phase)
            {
                int start=vertices.Count;
                Vertex(a,new Vector2(0,0),accent,phase);Vertex(b,new Vector2(.5f,1),accent,phase);Vertex(c,new Vector2(1,0),accent,phase);Triangle(start,start+1,start+2);
            }
            public Mesh Create(string name,int minimumVertices=3)
            {
                if(vertices.Count<minimumVertices || vertices.Count>2500) throw new InvalidOperationException(name+"의 메시 정점 예산을 확인하세요: "+vertices.Count);
                foreach(Vector3 vertex in vertices)
                    if(!float.IsFinite(vertex.x)||!float.IsFinite(vertex.y)||!float.IsFinite(vertex.z)) throw new InvalidOperationException(name+"의 메시 좌표가 유효하지 않습니다.");
                var mesh=new Mesh { name=name };
                try
                {
                    mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(indices,0);
                    mesh.RecalculateNormals();
                    Vector3[] normals=mesh.normals;
                    // 물방울·잎 끝의 중복 정점에도 유효한 법선을 제공한다.
                    for(int j=0;j<normals.Length;j++) if(normals[j].sqrMagnitude<.0001f) normals[j]=Vector3.up;
                    mesh.normals=normals;
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    // GPU 변형도 카메라 절두체 판정에 포함한다. CPU footprint는 원래 정점 반경을 쓴다.
                    Bounds bounds=mesh.bounds;bounds.Expand(.36f);mesh.bounds=bounds;
                    return mesh;
                }
                catch { UnityEngine.Object.DestroyImmediate(mesh);throw; }
            }
        }
    }
}
