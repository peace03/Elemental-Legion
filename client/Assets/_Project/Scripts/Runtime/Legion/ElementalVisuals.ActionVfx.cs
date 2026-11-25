using System.Collections.Generic;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        // 숫자는 인스턴스 셰이더의 동작 분기와 일치한다.
        internal enum UnitActionKind : byte { Move, Source, Travel, Contact, Hit, Heal, ShieldHit }
        private const int UnitActionCapacity = 224, MoveActionCapacity = 48;
        private const float UnitActionSnapshotWait = .18f;
        private const byte IdleActionMovement = 1, ActiveActionMovement = 2;
        private static readonly int ActionData = Shader.PropertyToID("_ActionData");
        private static readonly int ActionColor = Shader.PropertyToID("_ActionColor");
        private static readonly int ActionExtra = Shader.PropertyToID("_ActionExtra");
        private static readonly Color UnseenHealerTint = new Color(.39f, .92f, .74f, 1);

        [Header("원소 동작 셰이더")]
        [SerializeField, Range(.25f, 2f), Tooltip("원소 동작 효과의 가로 크기 배율입니다.")]
        private float actionVfxScale = 1;
        [SerializeField, Range(.1f, .6f), Tooltip("이동 자국 하나가 남는 시간(초)입니다.")]
        private float actionMoveDuration = .29f;
        [SerializeField, Range(.5f, 2f), Tooltip("발원과 피격 및 회복 효과의 지속 시간 배율입니다.")]
        private float actionCombatDuration = 1;

        private readonly Dictionary<int, int> actionDisplayIndices = new Dictionary<int, int>(Protocol.MaxUnits);
        private readonly HashSet<int> actionLiveBuildings = new HashSet<int>();
        private readonly PendingUnitAction[] pendingUnitActions = new PendingUnitAction[GameplayCodec.MaxEvents];
        private readonly UnitAction[] unitActions = new UnitAction[UnitActionCapacity];
        private readonly int[] actionPriorityCounts = new int[3];
        private readonly Matrix4x4[] actionMatrices = new Matrix4x4[UnitActionCapacity];
        private readonly Vector4[] actionDataValues = new Vector4[UnitActionCapacity];
        private readonly Vector4[] actionColors = new Vector4[UnitActionCapacity];
        private readonly Vector4[] actionExtraValues = new Vector4[UnitActionCapacity];
        private Material unitActionMaterial;
        private Mesh unitActionMesh;
        private MaterialPropertyBlock unitActionProperties;
        private int pendingUnitActionCount, unitActionCount;
        private int galleryLifeElement, galleryDarkMatterElement;

        private struct UnitAction
        {
            internal UnitActionKind Kind;
            internal ObservedEntityId Source, Target;
            internal Vector3 Position, End, Direction;
            internal Color Tint;
            internal int Style;
            internal float Start, Duration, Width, Length, Strength, Seed, MoveVariant;
        }

        private struct PendingUnitAction
        {
            internal NetworkEvent Event;
            internal float QueuedAt;
        }

        private void InitializeUnitActions(int lifeElement, int darkMatterElement)
        {
            if (!SystemInfo.supportsInstancing) return;
            galleryLifeElement = lifeElement;
            galleryDarkMatterElement = darkMatterElement;
            unitActionMaterial = Resources.Load<Material>("ElementActionVfx");
            if (unitActionMaterial == null || !unitActionMaterial.enableInstancing || !unitActionMaterial.shader.isSupported)
            {
                Debug.LogWarning("ElementActionVfx 인스턴싱 재질을 사용할 수 없어 기존 입자 효과를 재생합니다.", this);
                unitActionMaterial = null;
                return;
            }
            unitActionProperties = new MaterialPropertyBlock();
            unitActionMesh = new Mesh
            {
                name = "Element Action Quad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f),
                    new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            unitActionMesh.UploadMeshData(true);
        }

        private void ReleaseUnitActions()
        {
            if (unitActionMesh != null)
            {
                if (Application.isPlaying) Destroy(unitActionMesh);
                else DestroyImmediate(unitActionMesh);
            }
            unitActionMesh = null;
            unitActionMaterial = null;
            unitActionProperties = null;
        }

        private static ObservedEntityId ActionTarget(SimEvent data) => data.EntityId > 0
            ? new ObservedEntityId(data.EntityKind, data.EntityId)
            : new ObservedEntityId(data.TargetKind, data.TargetId);

        private void ObserveUnitActions(GameplayFrame frame)
        {
            if (frame == null || !frame.SpatialReady)
            {
                ClearUnitActions();
                return;
            }
            if (unitActionMaterial == null) return;
            actionLiveBuildings.Clear();
            foreach (BuildingView building in frame.Buildings)
                if (building.GhostEndTick == 0) actionLiveBuildings.Add(building.Id);
        }

        private bool QueueUnitAction(NetworkEvent entry)
        {
            SimEvent data = entry.Data;
            if (unitActionMaterial == null || pendingUnitActionCount >= pendingUnitActions.Length ||
                data.Kind != SimEventKind.Attack && data.Kind != SimEventKind.Impact && data.Kind != SimEventKind.Healed) return false;
            var target = ActionTarget(data);
            bool unitTarget = target.Id > 0 && target.Kind == ObservedEntityKind.Unit;
            bool unitAttack = data.Kind == SimEventKind.Attack && data.SourceKind == ObservedEntityKind.Unit &&
                data.SourceId > 0 && data.HasSourcePosition && ValidElement(data.Element);
            if (!unitTarget && !unitAttack) return false;
            pendingUnitActions[pendingUnitActionCount++] = new PendingUnitAction { Event = entry, QueuedAt = Now };
            return true;
        }

        internal static bool IsShieldAction(SimEventKind kind, float damage, bool observedShield) =>
            damage == 0 && (kind == SimEventKind.Impact || kind == SimEventKind.Attack && observedShield);

        private void IndexActionUnits(int count)
        {
            actionDisplayIndices.Clear();
            for (int index = 0; index < count; index++)
            {
                NetworkUnit unit = displayUnits[index].Unit;
                if (!unit.Ghost) actionDisplayIndices[unit.Id] = index;
            }
        }

        private void PlayUnitActions(float seconds, long latestUnitTick)
        {
            int deferredCount = 0;
            for (int index = 0; index < pendingUnitActionCount; index++)
            {
                PendingUnitAction pending = pendingUnitActions[index];
                SimEvent data = pending.Event.Data;
                var source = new ObservedEntityId(data.SourceKind, data.SourceId);
                var target = ActionTarget(data);
                int targetIndex = -1;
                bool unitTarget = target.Id > 0 && target.Kind == ObservedEntityKind.Unit &&
                    actionDisplayIndices.TryGetValue(target.Id, out targetIndex);
                bool originKnown = VisibleActionSource(data, source);
                // 관측 사건과 유닛 스냅샷은 서로 다른 채널로 도착한다. 알려진 대상의 최신 유닛 정보만 짧게 기다린다.
                if (latestUnitTick < pending.Event.Tick && seconds - pending.QueuedAt < UnitActionSnapshotWait &&
                    (target.Id > 0 && target.Kind == ObservedEntityKind.Unit && !unitTarget ||
                     source.Id > 0 && source.Kind == ObservedEntityKind.Unit && !originKnown))
                {
                    pendingUnitActions[deferredCount++] = pending;
                    continue;
                }

                Vector3 direction = originKnown ? new Vector3(data.Position.X - data.SourcePosition.X, 0,
                    data.Position.Y - data.SourcePosition.Y).normalized : Vector3.zero;

                float travel = 0;
                if (data.Kind == SimEventKind.Attack && originKnown && source.Kind == ObservedEntityKind.Unit)
                {
                    bool targetVisible = unitTarget || target.Kind == ObservedEntityKind.Building && actionLiveBuildings.Contains(target.Id);
                    Vector3 start = ActionUnitAnchor(actionDisplayIndices[source.Id]);
                    Vector3 end = unitTarget ? ActionUnitAnchor(targetIndex) :
                        targetVisible ? ActionWorldPosition(data.Position, bodyHeight + .42f) : start;
                    Vector3 aim = end - start;
                    aim.y = 0;
                    direction = aim.normalized;
                    travel = AddAttackActions(data.Element, source, targetVisible ? target : default, start, end,
                        targetVisible ? direction : Vector3.zero, seconds);
                    if (targetVisible && observation != null)
                        EmitAttackParticles(profiles[data.Element], start, end, target, source, accent: true);
                }

                if (!unitTarget) continue;
                // 판정은 이미 확정됐다. 연출상 접점에 닿는 시간에만 몸체와 피격 효과를 맞춘다.
                float contact = seconds + travel;
                if (data.Kind == SimEventKind.Attack && data.Amount > 0)
                    MarkBodyHit(target.Id, contact, direction, originKnown ? source : default);
                AddVictimAction(data, originKnown ? source : default, target, targetIndex, direction, contact);
                if (data.Kind == SimEventKind.Impact && originKnown && data.Amount > 0)
                    Emit(profiles[data.Element], renderedUnitBounds[targetIndex].center, 4, false, target,
                        Vector3.up * .6f, profiles[data.Element].Lifetime, cue:SimEventKind.Impact, source:source);
            }
            pendingUnitActionCount = deferredCount;
        }

        private bool VisibleActionSource(SimEvent data, ObservedEntityId source)
        {
            if (!data.HasSourcePosition || source.Id <= 0 || !ValidElement(data.Element)) return false;
            return source.Kind == ObservedEntityKind.Unit ? actionDisplayIndices.ContainsKey(source.Id) :
                source.Kind == ObservedEntityKind.Building && actionLiveBuildings.Contains(source.Id);
        }

        private Vector3 ActionWorldPosition(System.Numerics.Vector2 position, float height) =>
            new Vector3(position.X, GroundHeight(position.X, position.Y) + height, position.Y);

        private Vector3 ActionUnitAnchor(int index)
        {
            Bounds body = renderedUnitBounds[index];
            return body.center + Vector3.up * (body.extents.y * .55f);
        }

        private void AddVictimAction(SimEvent data, ObservedEntityId source, ObservedEntityId target, int index, Vector3 direction, float seconds)
        {
            NetworkUnit victim = displayUnits[index].Unit;
            bool heal = data.Kind == SimEventKind.Healed;
            bool observedShield = victim.Shield > 0 || motions.TryGetValue(victim.Id, out MotionState motion) && motion.PreviousShield;
            bool shield = IsShieldAction(data.Kind, data.Amount, observedShield);
            if (data.Amount <= 0 && !shield) return;

            float footprint = renderedUnitBounds[index].extents.x;
            bool originKnown = source.Id > 0;
            int element = heal && originKnown ? data.Element : victim.Element;
            UnitActionKind kind = heal ? UnitActionKind.Heal : shield ? UnitActionKind.ShieldHit : UnitActionKind.Hit;
            float healthShare = data.Amount / Mathf.Max(1, maxHealth[victim.Element]);
            float strength = shield ? .68f : Mathf.Clamp(.62f + healthShare, .62f, 1);
            Vector3 victimDirection = heal ? (originKnown ? Vector3.forward : Vector3.zero) : -direction;
            if (kind == UnitActionKind.Hit && victim.Element == waterIndex) victimDirection = direction;
            var action = MakeUnitAction(kind, element, source, target, renderedUnitBounds[index].center,
                victimDirection, seconds,
                (heal ? .49f : .28f) * actionCombatDuration, footprint * (heal ? 2.9f : 2.6f), strength);
            if (heal && !originKnown) action.Tint = UnseenHealerTint;
            AddUnitAction(action);
        }

        private float AddAttackActions(int element, ObservedEntityId source, ObservedEntityId target,
            Vector3 start, Vector3 end, Vector3 direction, float seconds)
        {
            float size = Mathf.Max(.55f, unitFootprint);
            AddUnitAction(MakeUnitAction(UnitActionKind.Source, element, source, default, start, direction, seconds,
                .20f * actionCombatDuration, size * 2.6f, .76f));
            if (target.Id <= 0) return 0;

            float distance = Vector3.Distance(start, end);
            float travel = Mathf.Clamp(distance / Mathf.Max(1, profiles[element].ProjectileSpeed), .065f, .21f);
            if (direction != Vector3.zero && distance > size * .5f)
            {
                var projectile = MakeUnitAction(UnitActionKind.Travel, element, source, target, start, direction,
                    seconds, travel, size * 1.55f, .85f);
                projectile.End = end;
                AddUnitAction(projectile);
            }
            else travel = 0;

            AddUnitAction(MakeUnitAction(UnitActionKind.Contact, element, source, target, end, -direction,
                seconds + travel, .19f * actionCombatDuration, size * 2.15f, .62f));
            return travel;
        }

        private UnitAction MakeUnitAction(UnitActionKind kind, int element, ObservedEntityId source, ObservedEntityId target,
            Vector3 position, Vector3 direction, float start, float duration, float size, float strength)
        {
            var profile = profiles[element];
            return new UnitAction
            {
                Kind = kind, Source = source, Target = target, Position = position, Direction = direction,
                Tint = profile.Tint, Style = profile.Style, Start = start, Duration = Mathf.Max(.05f, duration),
                Width = size * actionVfxScale, Length = size * actionVfxScale, Strength = strength,
                Seed = Mathf.Repeat((source.Id + target.Id) * .618034f + profile.Style * .037f, 1)
            };
        }

        private void RecordUnitActionMotion(NetworkUnit unit, Vector3 position,
            float footprint, float seconds, ref MotionState motion)
        {
            if (unitActionMaterial == null) return;
            if (motion.ActionMovement == 0 || motion.ActionMovementRevision != unit.MovementRevision)
            {
                if (motion.ActionMovement != 0) ForgetMoveActions(unit.Id);
                motion.ActionMovementRevision = unit.MovementRevision;
                motion.ActionMovement = IdleActionMovement;
                motion.ActionDirection = Vector3.zero;
                motion.Velocity = Vector3.zero;
                motion.ActionTrailAt = seconds + trailInterval * .5f;
                motions[unit.Id] = motion;
                return;
            }

            bool wasMoving = motion.ActionMovement == ActiveActionMovement;
            float minimumSpeed = wasMoving ? .24f : .48f;
            bool moving = motion.Velocity.sqrMagnitude >= minimumSpeed * minimumSpeed;
            if (!moving && !wasMoving) return;

            Vector3 direction = moving ? motion.Velocity.normalized : motion.ActionDirection;
            bool pivot = moving && wasMoving && Vector3.Dot(direction, motion.ActionDirection) < .55f;
            if (moving && seconds < motion.ActionTrailAt && !pivot) return;

            motion.ActionMovement = moving ? ActiveActionMovement : IdleActionMovement;
            motion.ActionDirection = direction;
            motion.ActionTrailAt = seconds + Mathf.Max(.08f, trailInterval) * (2.15f + Mathf.Repeat(unit.Id * .618034f, 1) * .8f);
            motions[unit.Id] = motion;
            if (actionPriorityCounts[0] >= MoveActionCapacity || !CanSeeMoveAction(position)) return;

            AddMoveAction(unit.Element, new ObservedEntityId(ObservedEntityKind.Unit, unit.Id), position, direction,
                footprint, seconds, moving ? (pivot ? 1 : 0) : 2);
        }

        private bool CanSeeMoveAction(Vector3 position)
        {
#if UNITY_EDITOR
            if (sceneViewCameras.Count != 0) return true;
#endif
            Vector3 onScreen = targetCamera.WorldToViewportPoint(position);
            return onScreen.z > 0 && onScreen.x >= -.08f && onScreen.x <= 1.08f && onScreen.y >= -.08f && onScreen.y <= 1.08f;
        }

        private void AddMoveAction(int element, ObservedEntityId source, Vector3 position, Vector3 direction,
            float footprint, float seconds, float variant)
        {
            Vector3 mark = position - direction * (footprint * .48f);
            mark.y = GroundHeight(mark.x, mark.z) + .105f;
            var stroke = MakeUnitAction(UnitActionKind.Move, element, source, default, mark, direction, seconds,
                actionMoveDuration, footprint * 1.74f, variant > 0 ? .53f : .37f);
            stroke.Length = stroke.Width * (variant > 0 ? 1.05f : 1.72f);
            stroke.MoveVariant = variant;
            AddUnitAction(stroke);
        }

        private static int ActionPriority(UnitActionKind kind) =>
            kind == UnitActionKind.Move ? 0 : kind < UnitActionKind.Hit ? 1 : 2;

        private void AddUnitAction(UnitAction action)
        {
            int priority = ActionPriority(action.Kind);
            if (priority == 0 && actionPriorityCounts[0] >= MoveActionCapacity) return;
            if (unitActionCount == unitActions.Length)
            {
                if (priority == 0 || (priority == 1 ? actionPriorityCounts[0] : actionPriorityCounts[0] + actionPriorityCounts[1]) == 0) return;
                int lowest = actionPriorityCounts[0] > 0 ? 0 : 1;
                for (int index = 0; index < unitActionCount; index++)
                    if (ActionPriority(unitActions[index].Kind) == lowest)
                    {
                        RemoveUnitAction(index);
                        break;
                    }
            }
            unitActions[unitActionCount++] = action;
            actionPriorityCounts[priority]++;
        }

        private void RemoveUnitAction(int index)
        {
            actionPriorityCounts[ActionPriority(unitActions[index].Kind)]--;
            unitActions[index] = unitActions[--unitActionCount];
        }

        private void ForgetMoveActions(int id)
        {
            for (int index = unitActionCount - 1; index >= 0; index--)
                if (unitActions[index].Kind == UnitActionKind.Move && unitActions[index].Source.Id == id) RemoveUnitAction(index);
        }

        private void ForgetUnitActions(ObservedEntityId entity)
        {
            for (int index = unitActionCount - 1; index >= 0; index--)
                if (unitActions[index].Source.Equals(entity) || unitActions[index].Target.Equals(entity)) RemoveUnitAction(index);
            int count = 0;
            for (int index = 0; index < pendingUnitActionCount; index++)
            {
                PendingUnitAction pending = pendingUnitActions[index];
                SimEvent data = pending.Event.Data;
                if (!ActionTarget(data).Equals(entity) && !new ObservedEntityId(data.SourceKind, data.SourceId).Equals(entity))
                    pendingUnitActions[count++] = pending;
            }
            pendingUnitActionCount = count;
            if (entity.Kind == ObservedEntityKind.Unit) actionDisplayIndices.Remove(entity.Id);
            else if (entity.Kind == ObservedEntityKind.Building) actionLiveBuildings.Remove(entity.Id);
        }

        private void ClearUnitActions()
        {
            ClearActionInstances();
            pendingUnitActionCount = 0;
            actionDisplayIndices.Clear();
            actionLiveBuildings.Clear();
        }

        private void ClearActionInstances()
        {
            unitActionCount = 0;
            System.Array.Clear(actionPriorityCounts, 0, actionPriorityCounts.Length);
        }

        private void ExpireUnitActions(float seconds)
        {
            for (int index = unitActionCount - 1; index >= 0; index--)
                if (seconds >= unitActions[index].Start + unitActions[index].Duration) RemoveUnitAction(index);
        }

        internal int CountUnitActions(UnitActionKind kind)
        {
            int count = 0;
            for (int index = 0; index < unitActionCount; index++)
                if (unitActions[index].Kind == kind) count++;
            return count;
        }

        private void DrawUnitActions(float seconds, bool gallery = false)
        {
            if (unitActionMaterial == null || unitActionCount == 0 || targetCamera == null) return;
            int count = 0;
            for (int index = unitActionCount - 1; index >= 0; index--)
            {
                UnitAction action = unitActions[index];
                if (!gallery && (!CanDrawActionEntity(action.Source) || !CanDrawActionEntity(action.Target)))
                {
                    RemoveUnitAction(index);
                    continue;
                }
                float phase = (seconds - action.Start) / action.Duration;
                if (phase < 0 || phase >= 1) continue;
                actionMatrices[count] = UnitActionPose(action, phase, gallery);
                actionDataValues[count] = new Vector4(phase, action.Style, (float)action.Kind, action.Strength);
                actionColors[count] = action.Tint;
                actionExtraValues[count] = new Vector4(action.Seed, action.Direction == Vector3.zero ? 1 : 0, action.MoveVariant, 0);
                count++;
            }
            if (count == 0) return;

            unitActionProperties.SetVectorArray(ActionData, actionDataValues);
            unitActionProperties.SetVectorArray(ActionColor, actionColors);
            unitActionProperties.SetVectorArray(ActionExtra, actionExtraValues);
            int layer = gameObject.layer;
            Graphics.DrawMeshInstanced(unitActionMesh, 0, unitActionMaterial, actionMatrices, count,
                unitActionProperties, ShadowCastingMode.Off, false, layer, targetCamera, LightProbeUsage.Off);
#if UNITY_EDITOR
            foreach (var camera in sceneViewCameras)
                Graphics.DrawMeshInstanced(unitActionMesh, 0, unitActionMaterial, actionMatrices, count,
                    unitActionProperties, ShadowCastingMode.Off, false, layer, camera, LightProbeUsage.Off);
#endif
        }

        private bool CanDrawActionEntity(ObservedEntityId entity) =>
            entity.Id <= 0 || (entity.Kind == ObservedEntityKind.Unit ? actionDisplayIndices.ContainsKey(entity.Id) :
                entity.Kind == ObservedEntityKind.Building && actionLiveBuildings.Contains(entity.Id));

        private Matrix4x4 UnitActionPose(UnitAction action, float phase, bool gallery)
        {
            Vector3 position = action.Position;
            Vector3 direction = action.Direction;
            float length = action.Length;
            if (!gallery && action.Kind >= UnitActionKind.Contact && action.Target.Kind == ObservedEntityKind.Unit &&
                actionDisplayIndices.TryGetValue(action.Target.Id, out int index)) position = ActionUnitAnchor(index);
            if (!gallery && action.Kind == UnitActionKind.Source && action.Source.Kind == ObservedEntityKind.Unit &&
                actionDisplayIndices.TryGetValue(action.Source.Id, out int sourceIndex)) position = ActionUnitAnchor(sourceIndex);

            Quaternion rotation = direction != Vector3.zero ? Quaternion.LookRotation(direction) : Quaternion.identity;
            if (action.Kind == UnitActionKind.Travel)
            {
                Vector3 end = !gallery && action.Target.Kind == ObservedEntityKind.Unit &&
                    actionDisplayIndices.TryGetValue(action.Target.Id, out int targetIndex) ? ActionUnitAnchor(targetIndex) : action.End;
                if (action.Style == 6 || action.Style == 7)
                {
                    if (!gallery && action.Source.Kind == ObservedEntityKind.Unit &&
                        actionDisplayIndices.TryGetValue(action.Source.Id, out int originIndex)) position = ActionUnitAnchor(originIndex);
                    Vector3 segment = end - position;
                    position += segment * .5f;
                    length = Mathf.Max(.05f, segment.magnitude);
                    if (segment.sqrMagnitude > .0025f) rotation = Quaternion.LookRotation(segment);
                }
                else
                {
                    position = Vector3.Lerp(position, end, phase);
                    position.y += Mathf.Sin(phase * Mathf.PI) * .28f;
                    length *= 1.45f;
                }
            }
            else if (action.Kind == UnitActionKind.Move)
                rotation = GroundRotation(position.x, position.z, action.Width * .4f) * rotation;

            return Matrix4x4.TRS(position, rotation, new Vector3(action.Width, 1, length));
        }

        private void AddGalleryUnitActions(int element, int index, Vector3 position, float seconds, float cycle, float footprint)
        {
            if (unitActionMaterial == null || cycle < 2 || cycle >= 8 && cycle < 10) return;
            var entity = new ObservedEntityId(ObservedEntityKind.Unit, index + 1);
            float start = seconds - GalleryActionElapsed(cycle);
            if (cycle < 4)
            {
                float variant = cycle >= 3.7f ? 2 : cycle >= 3.08f && cycle < 3.45f ? 1 : 0;
                AddMoveAction(element, entity, position, Vector3.right, footprint, start, variant);
                return;
            }
            if (cycle < 6)
            {
                Vector3 origin = position + Vector3.up * .46f;
                var dummy = new ObservedEntityId(ObservedEntityKind.Unit, Protocol.MaxUnits + index + 1);
                AddAttackActions(element, entity, dummy, origin, origin + Vector3.right * 2.7f, Vector3.right, start);
                return;
            }

            UnitActionKind kind = cycle < 8 ? UnitActionKind.Hit : cycle < 11 ? UnitActionKind.Heal : UnitActionKind.ShieldHit;
            float duration = (kind == UnitActionKind.Heal ? .49f : .28f) * actionCombatDuration;
            int theme = kind == UnitActionKind.Heal && element != galleryDarkMatterElement ? galleryLifeElement : element;
            AddUnitAction(MakeUnitAction(kind, theme, default, entity, position + Vector3.up * .7f, Vector3.left,
                start, duration, footprint * 2.6f, .8f));
        }

        private static float GalleryActionElapsed(float cycle)
        {
            float stageStart = cycle < 10 ? Mathf.Floor(cycle * .5f) * 2 : Mathf.Floor(cycle);
            return Mathf.Repeat(cycle - stageStart, .48f);
        }
    }
}
