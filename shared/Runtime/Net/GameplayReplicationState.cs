using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;

namespace ElementalLegion.Shared.Net
{
    /// <summary>매 틱의 허용 사건을 보존하고 전송 때 다시 시야로 거른다. Prepare→전송→Commit 순서다.</summary>
    public sealed class GameplayReplicationState
    {
        private NetworkEvent[] journal = Array.Empty<NetworkEvent>();
        private int journalCount;
        private readonly HashSet<int> conversions=new HashSet<int>();
        private readonly HashSet<ObservedEntityId> visibleIds=new HashSet<ObservedEntityId>();
        private readonly NetDataWriter body=new NetDataWriter();
        private long captured=-1,tick;
        private int owner;
        private uint revision,batch;
        private ulong serial;
        private bool prepared;
        public int ChunkCount=>(body.Length+GameplayCodec.PayloadBytes-1)/GameplayCodec.PayloadBytes;
        public int PacketBytes => body.Length + ChunkCount * GameplayCodec.HeaderBytes;
        public GameplayReplicationState(GameRules rules) {if(rules==null)throw new ArgumentNullException(nameof(rules));}
        public void Capture(WorldView view)
        {
            Bind(view);
            long captureTick = view.Tick;
            if (captureTick <= captured) return;
            captured = captureTick;
            List<SimEvent> events = view.EventBuffer;
            int incoming = events.Count;
            if (incoming == 0) return;

            conversions.Clear();
            foreach (SimEvent item in events)
                if ((item.Kind == SimEventKind.Converted || item.Kind == SimEventKind.Rescued) && item.EntityId > 0)
                    conversions.Add(item.EntityId);

            int dropIncoming = 0;
            if (incoming > GameplayCodec.MaxEvents - journalCount)
            {
                incoming = 0;
                foreach (SimEvent item in events)
                    if (KeepOnCapture(item)) incoming++;
                dropIncoming = TrimJournal(incoming - (GameplayCodec.MaxEvents - journalCount));
            }
            int required = journalCount + (incoming - dropIncoming);
            if (required > journal.Length)
            {
                int capacity = Math.Min(GameplayCodec.MaxEvents, Math.Max(required, journal.Length * 2));
                var replacement = new NetworkEvent[capacity];
                Array.Copy(journal, replacement, journalCount);
                journal = replacement;
            }
            foreach (SimEvent item in events)
            {
                if (!KeepOnCapture(item)) continue;
                if (dropIncoming > 0 && IsCosmetic(item.Kind)) { dropIncoming--; continue; }
                if (journalCount == GameplayCodec.MaxEvents) throw new ReplicationOverflowException();
                journal[journalCount] = new NetworkEvent(checked(++serial), captureTick, item);
                journalCount++;
            }
        }

        public void Prepare(WorldView view, uint fogRevision, int wireBudget = GameplayCodec.MaxBytes)
        {
            Bind(view);if(prepared||fogRevision==0)throw new InvalidOperationException("시야 기준 및 이전 프레임 Commit을 확인하세요.");
            GameplayCodec.WriteObservation(body, view);
            int capacity = GameplayCodec.EventCapacity(body.Length, Math.Min(wireBudget, GameplayCodec.MaxBytes));
            if (journalCount == 0)
            {
                GameplayCodec.WriteEvents(body, Array.Empty<NetworkEvent>(), 0);
            }
            else
            {
                // 직렬화를 끝내면 전송은 body만 읽으므로 임시 사건 배열을 즉시 돌려줄 수 있다.
                NetworkEvent[] outgoing = ArrayPool<NetworkEvent>.Shared.Rent(journalCount);
                try
                {
                    int count = FilterEvents(view, outgoing);
                    if (count > capacity) count = TrimOutgoing(outgoing, count, capacity);
                    GameplayCodec.WriteEvents(body, outgoing, count);
                }
                finally { ArrayPool<NetworkEvent>.Shared.Return(outgoing); }
            }
            tick=view.Tick;revision=fogRevision;batch=checked(batch+1);prepared=true;
        }

        private int FilterEvents(WorldView view, NetworkEvent[] outgoing)
        {
            visibleIds.Clear();
            visibleIds.EnsureCapacity(view.UnitBuffer.Count + view.BuildingBuffer.Count);
            foreach (UnitView unit in view.UnitBuffer)
                visibleIds.Add(new ObservedEntityId(ObservedEntityKind.Unit, unit.Id));
            foreach (BuildingView building in view.BuildingBuffer)
                visibleIds.Add(new ObservedEntityId(ObservedEntityKind.Building, building.Id));
            int count=0;
            for (int index = 0; index < journalCount; index++)
            {
                ref readonly NetworkEvent item = ref journal[index];
                SimEvent data=item.Data;
                if (data.Kind == SimEventKind.CoresProduced)
                {
                    if (data.OwnerId == view.PlayerId)
                    {
                        int collector = Visible(ObservedEntityKind.Building, data.EntityId) ? data.EntityId : 0;
                        var receipt = new SimEvent(data.Kind, data.OwnerId, 0, 0, Vector2.Zero, data.Amount,
                            entityId: collector, entityKind: ObservedEntityKind.Building);
                        outgoing[count++] = new NetworkEvent(item.Serial, item.Tick, receipt);
                    }
                    continue;
                }
                // 위치 없는 핵 획득은 소유자에게만 보낸다.
                if (data.Kind == SimEventKind.CorePickedUp && data.EntityId == 0)
                {
                    if (data.OwnerId == view.PlayerId) outgoing[count++] = new NetworkEvent(item.Serial, item.Tick, data);
                    continue;
                }
                bool alert=data.Kind==SimEventKind.BaseUnderAttack;
                // 분열 해금은 명령 결과처럼 본인에게만 보낸다(본진이 보이는 다른 관측자에게 새지 않게).
                bool command=data.Kind==SimEventKind.CommandRejected||data.Kind==SimEventKind.CommandApplied||data.Kind==SimEventKind.SplitUnlocked;
                bool personal=command||alert;
                if (personal ? data.OwnerId != view.PlayerId : !view.CanSeePoint(data.Position))
                {
                    // 시야 밖 핵 획득은 소유자에게 수량만 알려 준다.
                    if (data.Kind == SimEventKind.CorePickedUp && data.OwnerId == view.PlayerId)
                    {
                        var receipt = new SimEvent(data.Kind, data.OwnerId, 0, 0, Vector2.Zero, data.Amount, entityKind: ObservedEntityKind.Core);
                        outgoing[count++] = new NetworkEvent(item.Serial, item.Tick, receipt);
                    }
                    continue;
                }
                bool origin=!alert&&data.HasSourcePosition&&Visible(data.SourceKind,data.SourceId)&&view.CanSeePoint(data.SourcePosition);
                bool source=origin;
                bool ownerKnown=source||data.OwnerId==view.PlayerId||data.Kind==SimEventKind.Converted||data.Kind==SimEventKind.Rescued||data.Kind==SimEventKind.Trained;
                bool victim=data.Kind==SimEventKind.Death||data.Kind==SimEventKind.Converted||data.Kind==SimEventKind.Rescued||data.Kind==SimEventKind.Trained;
                bool target=!alert&&(victim&&data.EntityKind==ObservedEntityKind.Unit&&data.EntityId>0||Visible(data.TargetKind,data.TargetId));
                int entity=alert?0:data.EntityId;
                if(data.EntityKind==ObservedEntityKind.Unit&&!target||data.EntityKind==ObservedEntityKind.Building&&!Visible(data.EntityKind,entity))entity=0;
                var sanitized=new SimEvent(data.Kind,ownerKnown?data.OwnerId:-1,source?data.SourceId:0,target?data.TargetId:0,command?Vector2.Zero:data.Position,data.Amount,alert?0:data.Detail,alert?0:data.Sequence,
                    origin||victim?data.Element:-1,origin?data.SourcePosition:Vector2.Zero,origin,entity,data.EntityKind,
                    source?data.SourceKind:ObservedEntityKind.Unit,target&&data.TargetId>0?data.TargetKind:ObservedEntityKind.Unit);
                outgoing[count++]=new NetworkEvent(item.Serial,item.Tick,sanitized);
            }
            return count;
        }

        private bool KeepOnCapture(in SimEvent item)
        {
            if (item.Kind == SimEventKind.Death && item.EntityKind == ObservedEntityKind.Unit && conversions.Contains(item.EntityId)) return false;
            return item.EntityId != 0 || item.Kind != SimEventKind.Death && item.Kind != SimEventKind.Converted && item.Kind != SimEventKind.Rescued;
        }

        private int TrimJournal(int excess)
        {
            if (excess <= 0) return 0;
            int write = 0;
            for (int read = 0; read < journalCount; read++)
            {
                NetworkEvent item = journal[read];
                if (excess > 0 && IsCosmetic(item.Data.Kind)) { excess--; continue; }
                journal[write++] = item;
            }
            journalCount = write;
            return excess;
        }

        private static int TrimOutgoing(NetworkEvent[] outgoing, int count, int capacity)
        {
            int excess = count - capacity, write = 0;
            for (int read = 0; read < count; read++)
            {
                NetworkEvent item = outgoing[read];
                if (excess > 0 && IsCosmetic(item.Data.Kind)) { excess--; continue; }
                outgoing[write++] = item;
            }
            if (excess != 0) throw new ReplicationOverflowException();
            return write;
        }

        // 전투 표시만 줄이고 확정 결과·경제·명령·경보는 기존 신뢰 전송으로 유지한다.
        private static bool IsCosmetic(SimEventKind kind) => kind == SimEventKind.Attack || kind == SimEventKind.Impact ||
            kind == SimEventKind.Healed || kind == SimEventKind.ShieldPulse ||
            kind == SimEventKind.QuantumDeparted || kind == SimEventKind.QuantumArrived;

        public void WriteChunk(NetDataWriter writer,int part)
        {if(!prepared)throw new InvalidOperationException("Prepare가 필요합니다.");GameplayCodec.WriteChunk(writer,body,tick,owner,revision,batch,part);}

        /// <summary>준비된 조각을 독립 배열로 복사한다. 큐에서 전송이 끝날 때까지 보관할 수 있다.</summary>
        public byte[] CopyChunk(NetDataWriter header, int part)
        {
            if (!prepared) throw new InvalidOperationException("Prepare가 필요합니다.");
            return GameplayCodec.CopyChunk(header, body, tick, owner, revision, batch, part);
        }

        public void Commit()
        {
            if (!prepared) throw new InvalidOperationException("준비한 전송이 없습니다.");
            journalCount = 0;
            prepared = false;
        }
        private void Bind(WorldView view)
        {if(view.PlayerId<=0||owner!=0&&owner!=view.PlayerId)throw new ArgumentException("다른 수신자의 관측입니다.");owner=view.PlayerId;}
        private bool Visible(ObservedEntityKind kind,int id)=>id>0&&visibleIds.Contains(new ObservedEntityId(kind,id));
    }
}
