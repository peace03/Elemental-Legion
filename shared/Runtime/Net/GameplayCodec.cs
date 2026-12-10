using System;
using System.Numerics;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using LiteNetLib.Utils;

namespace ElementalLegion.Shared.Net
{
    /// <summary>자기 상태와 허용된 정적 관측·사건의 바이너리 계약이다.</summary>
    public static class GameplayCodec
    {
        public const int MaxBytes=1024*1024,MaxObjects=4096,MaxBuildings=1024,MaxEvents=Protocol.MaxUnits*2;
        public const int MaxCandidates = Protocol.MaxUnits;
        public const int HeaderBytes=29,PayloadBytes=Protocol.MaxDatagramBytes-HeaderBytes;
        public const int JourneyBytes=120;
        private const int EvacuationBytes = sizeof(long) * 3 + sizeof(byte);
        private const int SquadCombatBytes = 4 * sizeof(long);
        // 분대별 경유점 수(1바이트)는 고정부, 좌표 목록은 분대 기록 뒤 가변부다. RecallHeaderBytes는 그 뒤 양자 이동 머리 길이다.
        private const int SquadWaypointCountBytes = 4, RecallHeaderBytes = 1 + 8 + 8 + 2;
        // 시설 레코드의 상태 바이트다. bit0=옛자리 정지, bit1=양자 철수 시전 중인 원시핵.
        private const byte AbandonedBuildingFlag = 1, EvacuatingBuildingFlag = 2;
        private const int BuildingBytes=57, CandidateBytes=26, EventBytes=71, OwnStateBytes=352+SquadCombatBytes+SquadWaypointCountBytes+JourneyBytes+EvacuationBytes, StandingHeaderBytes=13, TrainingOrderBytes=10;
        // 양성 줄 하나: 건물 ID(4)·계열(1)·원소(4)·목적 분대(1)·시작 틱(8)·완료 틱(8)·대기 수(2).
        private const int TrainingLaneBytes=28;
        internal static void WriteBody(NetDataWriter writer,WorldView view,NetworkEvent[] events,int count)
        {
            WriteObservation(writer, view);
            WriteEvents(writer, events, count);
        }

        internal static void WriteObservation(NetDataWriter writer, WorldView view)
        {
            writer.Reset();PutPoint(writer,view.BasePosition);writer.Put(view.MainElement);writer.Put(view.BaseLevel);writer.Put(view.CoreBalance);
            writer.Put(view.Population);writer.Put(view.ReservedPopulation);writer.Put(view.PopulationCap);writer.Put(view.GarrisonCount);
            writer.Put(view.RallyingCount);
            writer.Put(view.TrainedCount);writer.Put(view.ConvertedCount);
            writer.Put(view.GarrisonArrivals);
            writer.Put(view.OwnBuildingCount); writer.Put(view.BattleWins);
            writer.Put(view.FocusAnchor);
            writer.Put(view.MoveSpeedRank);
            writer.Put(view.Roster);
            writer.Put((byte)((view.SplitUnlocked?1:0)|(view.SplitArmed?2:0)));writer.Put(view.SplitReadyTick);
            foreach(SquadView squad in view.Squads)
            {
                writer.Put(squad.Id);PutPoint(writer,squad.Position);PutPoint(writer,squad.Direction);
                PutPoint(writer,squad.Heading);PutPoint(writer,squad.Destination);writer.Put((byte)squad.Order);
                writer.Put(squad.AppliedSequence);writer.Put(squad.JoinedCount);writer.Put(squad.ReinforcingCount);
                writer.Put(squad.ReservedPopulation);writer.Put(squad.MovementRevision);writer.Put(squad.LastCombatTick);
                writer.Put((byte)squad.Waypoints.Length);
            }
            foreach(SquadView squad in view.Squads)
                foreach(Vector2 waypoint in squad.Waypoints.Span)PutPoint(writer,waypoint);
            writer.Put(view.RecallSquad);writer.Put(view.RecallEndTick);writer.Put(view.RecallReadyTick);
            writer.Put((ushort)view.RecallArrivalSlots.Count);
            foreach(Vector2 slot in view.RecallArrivalSlots)PutPoint(writer,slot);
            if(view.TrainingLanes.Count>byte.MaxValue||view.TrainingQueue.Count>Protocol.MaxUnits)throw new ReplicationOverflowException();
            // 양성 줄은 완공 양성소마다 하나이고, 대기 주문은 줄 순서대로 각 줄의 WaitingCount개씩 이어진다.
            writer.Put((byte)view.TrainingLanes.Count);
            foreach(TrainingLaneView lane in view.TrainingLanes)
            {
                writer.Put(lane.BuildingId);writer.Put((byte)lane.Group);writer.Put(lane.Element);writer.Put(lane.TargetSquad);
                writer.Put(lane.StartTick);writer.Put(lane.EndTick);writer.Put((ushort)lane.WaitingCount);
            }
            foreach (TrainingOrderView order in view.TrainingQueue)
            {
                writer.Put(order.Id);
                writer.Put((byte)order.Element);
                writer.Put(order.TargetSquad);
            }
            WriteJourney(writer,view.Journey);
            EvacuationView evacuation = view.Evacuation;
            writer.Put(evacuation.WarningEndTick);
            writer.Put(evacuation.SiegeEndTick);
            writer.Put(evacuation.EndTick);
            writer.Put((byte)(evacuation.Used ? 1 : 0));
            foreach(int value in view.ElementCounts)writer.Put(value);
            writer.Put(view.Standings.Count);
            foreach (PlayerStanding standing in view.Standings)
            {
                writer.Put(standing.PlayerId);
                writer.Put(standing.Score);
                writer.Put((byte)standing.ColorId);
                writer.Put(standing.Nickname);
            }
            writer.Put(view.OwnerColors.Count);
            foreach (OwnerColorView ownerColor in view.OwnerColors) { writer.Put(ownerColor.PlayerId); writer.Put((byte)ownerColor.ColorId); }
            if(view.Buildings.Count>MaxBuildings||view.Cores.Count>MaxObjects||view.Areas.Count>MaxObjects||view.Candidates.Count>MaxCandidates)throw new ReplicationOverflowException();
            writer.Put(view.Buildings.Count);foreach(BuildingView building in view.Buildings)
            {
                writer.Put(building.Id);writer.Put(building.OwnerId);writer.Put((byte)building.Kind);PutPoint(writer,building.Position);writer.Put(building.Radius);
                writer.Put(building.Health);writer.Put(building.MaxHealth);
                writer.Put(building.TowerElement < 0 ? Protocol.NoTowerElement : (byte)building.TowerElement);
                writer.Put(building.GhostEndTick);
                writer.Put(building.ConstructionEndTick);
                bool own = building.OwnerId == view.PlayerId;
                FacilityUpgradeRanks ranks = own ? building.UpgradeRanks : default;
                writer.Put(ranks.A);
                writer.Put(ranks.B);
                writer.Put((byte)((building.Abandoned ? AbandonedBuildingFlag : 0) | (building.Evacuating ? EvacuatingBuildingFlag : 0)));
                writer.Put(own ? building.NextProductionTick : 0);
            }
            writer.Put(view.Cores.Count);foreach(CoreView core in view.Cores)
            {writer.Put(core.Id);writer.Put(core.Amount);PutPoint(writer,core.Position);writer.Put(core.EndTick);}
            writer.Put(view.Areas.Count);foreach(AreaView area in view.Areas)
            {writer.Put(area.Id);writer.Put((byte)area.Kind);PutPoint(writer,area.Position);writer.Put(area.Radius);writer.Put(area.EndTick);}
            writer.Put(view.Candidates.Count);foreach(ConversionCandidateView candidate in view.Candidates)
            {
                writer.Put(candidate.Id);writer.Put((byte)candidate.Element);PutPoint(writer,candidate.Position);
                writer.Put(candidate.EndTick);writer.Put((byte)candidate.Role);writer.Put(candidate.ProgressTicks);
            }
        }

        internal static int EventCapacity(int observationBytes, int wireBudget)
        {
            // 조각 헤더와 WSS 세대 헤더를 포함한 바이트 한도에서 실제 본문에 쓸 수 있는 양을 계산한다.
            const int envelope = HeaderBytes + OnlineFrame.HeaderBytes;
            const int chunkBytes = PayloadBytes + envelope;
            int payloadBudget = wireBudget / chunkBytes * PayloadBytes + Math.Max(0, wireBudget % chunkBytes - envelope);
            int available = payloadBudget - observationBytes - sizeof(int);
            if (available < 0) throw new ReplicationOverflowException();
            return Math.Min(MaxEvents, available / EventBytes);
        }

        internal static void WriteEvents(NetDataWriter writer, NetworkEvent[] events, int count)
        {
            if (count > MaxEvents || writer.Length + sizeof(int) + count * EventBytes > MaxBytes) throw new ReplicationOverflowException();
            writer.EnsureFit(sizeof(int) + count * EventBytes);
            writer.Put(count);
            for(int index=0;index<count;index++)
            {
                NetworkEvent item=events[index];SimEvent data=item.Data;
                writer.Put((byte)data.Kind);writer.Put(data.OwnerId);writer.Put(data.SourceId);writer.Put(data.TargetId);PutPoint(writer,data.Position);
                writer.Put(data.Amount);writer.Put(data.Detail);writer.Put(data.Sequence);writer.Put((short)data.Element);writer.Put((byte)(data.HasSourcePosition?1:0));
                PutPoint(writer,data.SourcePosition);writer.Put((byte)data.EntityKind);writer.Put(data.EntityId);writer.Put(item.Tick);writer.Put(item.Serial);
                writer.Put((byte)data.SourceKind);writer.Put((byte)data.TargetKind);
            }
        }

        internal static void WriteChunk(NetDataWriter output,NetDataWriter body,long tick,int owner,uint revision,uint batch,int part)
        {
            int offset = WriteChunkHeader(output, body.Length, tick, owner, revision, batch, part);
            output.Put(body.Data, offset, Math.Min(PayloadBytes, body.Length - offset));
        }

        internal static byte[] CopyChunk(NetDataWriter header, NetDataWriter body, long tick, int owner, uint revision, uint batch, int part)
        {
            int offset = WriteChunkHeader(header, body.Length, tick, owner, revision, batch, part);
            int payload = Math.Min(PayloadBytes, body.Length - offset);
            var packet = new byte[HeaderBytes + payload];
            header.AsReadOnlySpan().CopyTo(packet);
            body.AsReadOnlySpan().Slice(offset, payload).CopyTo(packet.AsSpan(HeaderBytes));
            return packet;
        }

        private static int WriteChunkHeader(NetDataWriter output, int bodyLength, long tick, int owner, uint revision, uint batch, int part)
        {
            int offset = checked(part * PayloadBytes);
            if (offset < 0 || offset >= bodyLength) throw new ArgumentOutOfRangeException(nameof(part));
            output.Reset();output.Put((byte)PacketKind.Gameplay);output.Put(tick);output.Put(owner);output.Put(revision);output.Put(batch);output.Put(bodyLength);output.Put(offset);
            return offset;
        }

        internal static bool ReadBody(NetDataReader reader,GameRules rules,GameplayFrame frame,long tick,int owner,uint revision,bool allowOverPopulationCap=false)
        {
            if(reader.AvailableBytes<OwnStateBytes+rules.Elements.Count*4+28)return false;
            frame.Tick=tick;frame.PlayerId=owner;frame.Revision=revision;frame.BasePosition=Point(reader);frame.MainElement=reader.GetInt();frame.BaseLevel=reader.GetInt();frame.CoreBalance=reader.GetLong();
            frame.Population=reader.GetInt();frame.ReservedPopulation=reader.GetInt();frame.PopulationCap=reader.GetInt();frame.GarrisonCount=reader.GetInt();
            frame.RallyingCount = reader.GetInt();
            if (frame.RallyingCount < 0 || frame.RallyingCount > frame.GarrisonCount) return false;
            frame.TrainedCount=reader.GetLong();frame.ConvertedCount=reader.GetLong();
            frame.GarrisonArrivals = reader.GetLong();
            frame.OwnBuildingCount = reader.GetInt();
            frame.BattleWins = reader.GetLong();
            frame.FocusAnchor=reader.GetByte();if(frame.FocusAnchor<1||frame.FocusAnchor>4)return false;
            frame.MoveSpeedRank=reader.GetByte();
            frame.Roster=reader.GetULong();
            byte split=reader.GetByte();frame.SplitReadyTick=reader.GetLong();
            frame.SplitUnlocked=(split&1)!=0;frame.SplitArmed=(split&2)!=0;
            // 양성 가능 목록은 실제 원소만 담고 주력 원소를 포함한다. 분열은 해금 뒤에만 무장된다.
            if(rules.Elements.Count<64&&frame.Roster>>rules.Elements.Count!=0||frame.MainElement<0||frame.MainElement>=rules.Elements.Count||
                (frame.Roster&(1UL<<frame.MainElement))==0||split>3||frame.SplitArmed&&!frame.SplitUnlocked||
                frame.SplitReadyTick<0||frame.SplitReadyTick>tick+rules.SplitCooldownTicks)return false;
            int squadPopulation=0,squadReservations=0,waypointTotal=0;
            Span<int> waypointCounts=stackalloc int[4];
            for(int index=0;index<4;index++)
            {
                byte id=reader.GetByte();Vector2 position=Point(reader),direction=Point(reader),heading=Point(reader),destination=Point(reader);
                SquadOrderKind order=(SquadOrderKind)reader.GetByte();ulong sequence=reader.GetULong();
                int joined=reader.GetInt(),reinforcing=reader.GetInt(),reserved=reader.GetInt();uint movement=reader.GetUInt();
                long combatTick=reader.GetLong();int waypoints=reader.GetByte();
                // 경유점은 지점 이동 중에만 있고, 현재 목적지를 합쳐 상한을 넘지 않는다.
                if(waypoints>SquadView.MaxRoutePoints-1||waypoints>0&&order!=SquadOrderKind.MoveTo)return false;
                if(id!=index+1||!ValidPoint(position,rules)||!ValidPoint(destination,rules)||!ValidDirection(direction)||!ValidDirection(heading)||
                    order>SquadOrderKind.MoveTo||joined<0||joined>rules.MaxPopulation||reinforcing<0||reinforcing>rules.MaxPopulation||reserved<0||reserved>rules.MaxPopulation||
                    combatTick<0||combatTick>tick)return false;
                squadPopulation+=joined+reinforcing;squadReservations+=reserved;
                waypointCounts[index]=waypoints;waypointTotal+=waypoints;
                frame.SquadBuffer[index]=new SquadView(id,position,direction,heading,destination,order,sequence,joined,reinforcing,reserved,movement,combatTick);
            }
            if(reader.AvailableBytes<waypointTotal*8+RecallHeaderBytes)return false;
            for(int index=0;index<4;index++)
            {
                int start=index*(SquadView.MaxRoutePoints-1);
                for(int point=0;point<waypointCounts[index];point++)
                {
                    Vector2 waypoint=Point(reader);
                    if(!ValidPoint(waypoint,rules))return false;
                    frame.WaypointBuffer[start+point]=waypoint;
                }
                SquadView squad=frame.SquadBuffer[index];
                frame.SquadBuffer[index]=new SquadView(squad.Id,squad.Position,squad.Direction,squad.Heading,squad.Destination,squad.Order,
                    squad.AppliedSequence,squad.JoinedCount,squad.ReinforcingCount,squad.ReservedPopulation,squad.MovementRevision,
                    squad.LastCombatTick,new ReadOnlyMemory<Vector2>(frame.WaypointBuffer,start,waypointCounts[index]));
            }
            if(squadPopulation!=frame.Population||squadReservations!=frame.ReservedPopulation)return false;
            frame.RecallSquad=reader.GetByte();frame.RecallEndTick=reader.GetLong();frame.RecallReadyTick=reader.GetLong();
            frame.RecallSlotCount=reader.GetUShort();
            if(frame.RecallSquad>3||frame.RecallReadyTick<0||frame.RecallReadyTick>tick+rules.RecallCooldownTicks||
                (frame.RecallSquad==0?frame.RecallEndTick!=0:frame.RecallEndTick<=tick||frame.RecallEndTick>tick+rules.RecallCastTicks||frame.RecallReadyTick>tick)||
                frame.RecallSlotCount!=rules.RecallReservedSlotCount||reader.AvailableBytes<frame.RecallSlotCount*8+1+JourneyBytes+EvacuationBytes+rules.Elements.Count*4+28)return false;
            float clearance=rules.BaseRadius+rules.MinimumSeparation*0.5f;
            for(int index=0;index<frame.RecallSlotCount;index++)
            {
                Vector2 slot=Point(reader);float distance=Vector2.DistanceSquared(slot,frame.BasePosition);
                if(!ValidPoint(slot,rules)||distance<clearance*clearance||distance>rules.BuildRadius*rules.BuildRadius)return false;
                for(int prior=0;prior<index;prior++)
                    if(Vector2.DistanceSquared(slot,frame.RecallSlotBuffer[prior])<rules.MinimumSeparation*rules.MinimumSeparation)return false;
                frame.RecallSlotBuffer[index]=slot;
            }
            int active=0,waiting=0;
            Span<int> queueReservations=stackalloc int[4];queueReservations.Clear();
            int laneCount=reader.GetByte();
            int forgeLimit=rules.ForgeLimit(BuildingKind.NatureForge)+rules.ForgeLimit(BuildingKind.EnergyForge);
            if(laneCount>forgeLimit||reader.AvailableBytes<laneCount*TrainingLaneBytes)return false;
            frame.TrainingLaneBuffer.Clear();
            int previousForge=0,natureLanes=0;
            for(int lane=0;lane<laneCount;lane++)
            {
                int buildingId=reader.GetInt();int group=reader.GetByte();int element=reader.GetInt();byte target=reader.GetByte();
                long start=reader.GetLong(),end=reader.GetLong();int laneWaiting=reader.GetUShort();
                // 줄은 건물 ID 오름차순이고 계열마다 최대 채수 이하다.
                if(buildingId<=previousForge||group>(int)ElementGroup.Energy)return false;
                if(group==(int)ElementGroup.Nature)natureLanes++;
                if(natureLanes>rules.ForgeLimit(BuildingKind.NatureForge)||lane+1-natureLanes>rules.ForgeLimit(BuildingKind.EnergyForge))return false;
                // 양성소는 그 계열의 원소만 받고, 비어 있으면 목적지·시각·대기 수가 모두 0이다.
                // 서버는 완료 틱에 같은 틱 안에서 유닛을 내보내므로 진행 중인 줄의 종료 틱은 항상 현재 틱보다 뒤다.
                if(element<-1||element>=rules.Elements.Count||element>=0&&(int)rules.Elements[element].Group!=group||
                    (element>=0 ? target<1||target>4||start<0||start>tick||end<=tick
                        : target!=0||start!=0||end!=0||laneWaiting!=0))return false;
                frame.TrainingLaneBuffer.Add(element<0?TrainingLaneView.Idle(buildingId,(ElementGroup)group)
                    :new TrainingLaneView(buildingId,(ElementGroup)group,element,target,start,end,laneWaiting));
                if(element>=0){active++;queueReservations[target-1]++;}
                waiting+=laneWaiting;
                previousForge=buildingId;
            }
            if (frame.GarrisonArrivals < 0 || frame.OwnBuildingCount < 0 || frame.OwnBuildingCount > MaxBuildings ||
                frame.BattleWins < 0 || frame.BattleWins > int.MaxValue) return false;
            if(!ValidPoint(frame.BasePosition,rules)||!rules.StartingElements.Contains(frame.MainElement)||frame.BaseLevel<1||frame.BaseLevel>rules.MaxBaseLevel||frame.CoreBalance<0||frame.Population<0||frame.Population>rules.MaxPopulation||(!allowOverPopulationCap&&frame.PopulationCap<frame.Population)||frame.PopulationCap>rules.MaxPopulation||frame.GarrisonCount<0||frame.GarrisonCount>frame.Population||frame.TrainedCount<0||frame.ConvertedCount<0||frame.TrainedCount>long.MaxValue-frame.ConvertedCount)return false;
            if (frame.ReservedPopulation < 0 ||
                // 상한 초과 인구는 싱글플레이 치트 경로에서만 허용하고, 그때도 예약은 플레이어 최대 인구 이하로 제한한다.
                (allowOverPopulationCap && frame.Population > frame.PopulationCap ? frame.ReservedPopulation > rules.MaxPopulation
                    : frame.ReservedPopulation > frame.PopulationCap - frame.Population) ||
                waiting>rules.MaxPopulation||waiting+active>frame.ReservedPopulation) return false;
            // 공용 이동속도 단계도 원시핵 레벨 잠금을 지켜야 한다.
            if(frame.MoveSpeedRank>GameRules.MaxFacilityUpgradeRank||frame.MoveSpeedRank!=0&&GameRules.FacilityUpgradeRequiredLevel(frame.MoveSpeedRank)>frame.BaseLevel)return false;
            int available = reader.AvailableBytes - JourneyBytes - EvacuationBytes - rules.Elements.Count * 4 - 28;
            if (available < 0 || waiting > available / TrainingOrderBytes) return false;
            frame.TrainingQueueBuffer.Clear();
            for (int lane = 0; lane < frame.TrainingLaneBuffer.Count; lane++)
            {
                TrainingLaneView forgeLane = frame.TrainingLaneBuffer[lane];
                ulong previousOrder = 0;
                for (int index = 0; index < forgeLane.WaitingCount; index++)
                {
                    ulong orderId = reader.GetULong();
                    int element = reader.GetByte();
                    byte target=reader.GetByte();
                    // 대기 주문은 그 양성소 계열의 원소이고, 양성소 안에서는 번호가 오름차순이다.
                    if (element >= rules.Elements.Count||target<1||target>4||rules.Elements[element].Group!=forgeLane.Group||orderId<=previousOrder) return false;
                    frame.OrderIdScratch[frame.TrainingQueueBuffer.Count] = orderId;
                    queueReservations[target-1]++;
                    frame.TrainingQueueBuffer.Add(new TrainingOrderView(orderId, element,target,forgeLane.BuildingId));
                    previousOrder = orderId;
                }
            }
            // 주문 번호는 양성소들이 공유하는 플레이어 번호라 양성소 사이에서도 겹치지 않는다(겹치면 취소 대상이 모호해진다).
            Array.Sort(frame.OrderIdScratch, 0, waiting);
            for (int index = 1; index < waiting; index++)
                if (frame.OrderIdScratch[index] == frame.OrderIdScratch[index - 1]) return false;
            for(int index=0;index<4;index++)if(queueReservations[index]>frame.SquadBuffer[index].ReservedPopulation)return false;
            if(!TryReadJourney(reader,owner,out var journey))return false;
            frame.Journey=journey;
            if (!ReadEvacuation(reader, rules, tick, frame)) return false;
            int population=0;for(int index=0;index<frame.Composition.Length;index++)
            {int value=reader.GetInt();if(value<0||value>rules.MaxPopulation)return false;frame.Composition[index]=value;population+=value;}
            if(population!=frame.Population)return false;
            if (!ReadStandings(reader, rules, frame)) return false;
            if (!Count(reader, rules.MaxPlayers, 5, out int ownerColorCount)) return false;
            frame.OwnerColorBuffer.Clear();
            int previousOwner = -1, usedColors = 0;
            for (int index = 0; index < ownerColorCount; index++)
            {
                int id = reader.GetInt(), color = reader.GetByte();
                if (id <= previousOwner || id < 0 || !PlayerPalette.IsValid(color) || (usedColors & (1 << color)) != 0) return false;
                frame.OwnerColorBuffer.Add(new OwnerColorView(id, color));
                previousOwner = id; usedColors |= 1 << color;
            }
            foreach (PlayerStanding standing in frame.StandingBuffer)
            {
                bool found = false;
                foreach (OwnerColorView color in frame.OwnerColorBuffer)
                    if (color.PlayerId == standing.PlayerId && color.ColorId == standing.ColorId) found = true;
                if (!found) return false;
            }
            if(!Count(reader,MaxBuildings,BuildingBytes,out frame.BuildingCount))return false;int previous=0;
            for(int index=0;index<frame.BuildingCount;index++)
            {
                int id=reader.GetInt(),player=reader.GetInt();BuildingKind kind=(BuildingKind)reader.GetByte();Vector2 position=Point(reader);float radius=reader.GetFloat();
                float health=reader.GetFloat(),maxHealth=reader.GetFloat();int element=reader.GetByte();long ghostEnd=reader.GetLong();
                long constructionEnd = reader.GetLong();
                var ranks = new FacilityUpgradeRanks(reader.GetByte(), reader.GetByte());
                byte flags = reader.GetByte();
                long nextProduction = reader.GetLong();
                bool abandoned = (flags & AbandonedBuildingFlag) != 0, evacuating = (flags & EvacuatingBuildingFlag) != 0;
                if(id<=previous||player<=0||kind>BuildingKind.Dome||!ValidPoint(position,rules)||!Protocol.Finite(radius)||radius<=0||radius>rules.MapSize||
                    !Protocol.Finite(health)||!Protocol.Finite(maxHealth)||health<=0||health>maxHealth||maxHealth!=rules.BuildingHealth(kind)||
                    ghostEnd!=0&&ghostEnd<=tick || flags>(AbandonedBuildingFlag|EvacuatingBuildingFlag) || abandoned && (kind==BuildingKind.Base || constructionEnd!=0) ||
                    evacuating && (kind!=BuildingKind.Base || ghostEnd!=0))return false;
                if (constructionEnd != 0 && (constructionEnd <= tick || ghostEnd != 0 ||
                    constructionEnd - tick > rules.BuildingConstructionTicks(kind))) return false;
                if (element == Protocol.NoTowerElement) element = -1;
                if (!ConstructionSystem.ValidTowerElement(rules, kind, element)) return false;
                // 갈래별 단계는 자기 완공 시설에만 있고, 각 갈래가 시설에 있는 단계이며 원시핵 레벨 잠금을 지켜야 한다.
                if (ranks.Total != 0 && (player != owner || constructionEnd != 0) ||
                    !rules.ValidFacilityUpgradeRanks(kind, ranks, frame.BaseLevel)) return false;
                bool producing = player == owner && kind == BuildingKind.Collector && ghostEnd == 0 && constructionEnd == 0 && !abandoned;
                if (producing ? nextProduction <= tick || nextProduction - tick > rules.CollectorProductionTicks(ranks) : nextProduction != 0) return false;
                previous=id;frame.BuildingBuffer[index]=new BuildingView(id,player,kind,position,radius,health,maxHealth,element,ghostEnd,constructionEnd,
                    ranks,nextProduction,abandoned,evacuating);
            }
            if(!Count(reader,MaxObjects,24,out frame.CoreCount))return false;previous=0;
            for(int index=0;index<frame.CoreCount;index++)
            {
                int id=reader.GetInt(),amount=reader.GetInt();Vector2 position=Point(reader);long end=reader.GetLong();
                if(id<=previous||amount<=0||!ValidPoint(position,rules)||end<tick)return false;
                previous=id;frame.CoreBuffer[index]=new CoreView(id,amount,position,end);
            }
            if(!Count(reader,MaxObjects,25,out frame.AreaCount))return false;previous=0;
            for(int index=0;index<frame.AreaCount;index++)
            {
                int id=reader.GetInt();ReactionKind kind=(ReactionKind)reader.GetByte();Vector2 position=Point(reader);float radius=reader.GetFloat();long end=reader.GetLong();
                if(id<=previous||kind>ReactionKind.StellarFlash||!ValidPoint(position,rules)||!Protocol.Finite(radius)||radius<=0||radius>rules.MapSize||end<tick)return false;
                previous=id;frame.AreaBuffer[index]=new AreaView(id,kind,position,radius,end);
            }
            if(!Count(reader,MaxCandidates,CandidateBytes,out frame.CandidateCount))return false;previous=0;
            for(int index=0;index<frame.CandidateCount;index++)
            {
                int id=reader.GetInt(),element=reader.GetByte();Vector2 position=Point(reader);long end=reader.GetLong();
                RecoveryRole role=(RecoveryRole)reader.GetByte();int progress=reader.GetInt();
                if(id<=previous||element>=rules.Elements.Count||!ValidPoint(position,rules)||end<=tick||end-tick>rules.PvpRecoveryLifetimeTicks||
                    role>RecoveryRole.Rescue||progress<0||progress>rules.PvpRecoverySecureTicks||role==RecoveryRole.Observer&&progress!=0)return false;
                previous=id;frame.CandidateBuffer[index]=new ConversionCandidateView(id,element,position,end,role,progress);
            }
            if(!Count(reader,MaxEvents,EventBytes,out frame.EventCount)||reader.AvailableBytes!=frame.EventCount*EventBytes)return false;
            ulong previousSerial=0;long previousTick=-1;
            for(int index=0;index<frame.EventCount;index++)
            {
                SimEventKind kind=(SimEventKind)reader.GetByte();int player=reader.GetInt(),source=reader.GetInt(),target=reader.GetInt();Vector2 position=Point(reader);
                float amount=reader.GetFloat();int detail=reader.GetInt();ulong sequence=reader.GetULong();int element=reader.GetShort();byte hasOrigin=reader.GetByte();
                Vector2 origin=Point(reader);ObservedEntityKind entityKind=(ObservedEntityKind)reader.GetByte();int entity=reader.GetInt();long at=reader.GetLong();ulong serial=reader.GetULong();
                ObservedEntityKind sourceKind=(ObservedEntityKind)reader.GetByte(),targetKind=(ObservedEntityKind)reader.GetByte();
                if(kind>SimEventKind.SplitDash||player< -1||player==0||source<0||target<0||!ValidPoint(position,rules)||!Protocol.Finite(amount)||amount<0||element< -1||element>=rules.Elements.Count||hasOrigin>1||entityKind>ObservedEntityKind.Candidate||entity<0||at<previousTick||at<0||at>tick||serial<=previousSerial)return false;
                if(sourceKind!=ObservedEntityKind.Unit&&sourceKind!=ObservedEntityKind.Building||
                    targetKind!=ObservedEntityKind.Unit&&targetKind!=ObservedEntityKind.Building||
                    source==0&&sourceKind!=ObservedEntityKind.Unit||target==0&&targetKind!=ObservedEntityKind.Unit)return false;
                if(hasOrigin==0 ? origin!=Vector2.Zero : source==0||element<0||!ValidPoint(origin,rules))return false;
                // 양자 출발·도착은 위치와 종류만 담는다. 소유자·시전 시각·목적지 등은 함께 보내지 않는다.
                if((kind==SimEventKind.QuantumDeparted||kind==SimEventKind.QuantumArrived)&&(player!=-1||source!=0||target!=0||entity!=0||
                    detail<(int)QuantumMotionKind.Recall||detail>(int)QuantumMotionKind.Evacuation||sequence!=0||element!=-1||hasOrigin!=0||amount!=0))return false;
                if(kind==SimEventKind.BaseUnderAttack&&(player!=owner||source!=0||target!=0||entity!=0||detail!=0||sequence!=0||element!=-1||hasOrigin!=0||amount<0))return false;
                // int.MaxValue를 f32로 보내면 2^31로 반올림되므로 전송된 값의 상한도 f32로 비교한다.
                if (kind == SimEventKind.CorePickedUp && (entityKind != ObservedEntityKind.Core || amount <= 0 ||
                    amount > (float)int.MaxValue || amount != MathF.Truncate(amount) ||
                    (entity == 0 && (player != owner || source != 0 || target != 0 || position != Vector2.Zero ||
                        detail != 0 || sequence != 0 || element != -1 || hasOrigin != 0)))) return false;
                if (kind == SimEventKind.CoresProduced && (player != owner || entityKind != ObservedEntityKind.Building ||
                    amount <= 0 || amount > (float)int.MaxValue || amount != MathF.Truncate(amount) ||
                    source != 0 || target != 0 || position != Vector2.Zero || detail != 0 || sequence != 0 || element != -1 ||
                    hasOrigin != 0 || (entity != 0 && !IsOwnCollector(frame.Buildings, entity, owner)))) return false;
                if(kind==SimEventKind.Reaction&&(detail<0||detail>(int)ReactionKind.StellarFlash)||
                    kind==SimEventKind.CommandRejected&&(player!=owner||sequence==0||detail<=0||detail>(int)CommandFailure.SplitUnavailable)||
                    kind==SimEventKind.CommandApplied&&(player!=owner||sequence==0||
                        !ValidAppliedCommand(detail,amount,rules)))return false;
                frame.EventBuffer[index]=new NetworkEvent(serial,at,new SimEvent(kind,player,source,target,position,amount,detail,sequence,element,origin,hasOrigin!=0,entity,entityKind,sourceKind,targetKind));
                previousSerial=serial;previousTick=at;
            }
            return true;
        }
        private static bool ReadEvacuation(NetDataReader reader, GameRules rules, long tick, GameplayFrame frame)
        {
            long warningEnd = reader.GetLong(), siegeEnd = reader.GetLong();
            long end = reader.GetLong();
            byte used = reader.GetByte();
            if (warningEnd < 0 || warningEnd - tick > rules.SiegeWarningTicks ||
                siegeEnd < 0 || siegeEnd - tick > rules.SiegeWarningTicks + rules.DefenseAlarmRepeatTicks ||
                used > 1 || end < 0 || (end != 0 && (rules.EvacuationMinimumDistance <= 0 || used != 0 || frame.RecallSquad != 0 ||
                    end <= tick || end - tick > rules.EvacuationCastTicks)))
                return false;
            frame.Evacuation = new EvacuationView(warningEnd, siegeEnd, end, used != 0);
            return true;
        }

        internal static void WriteJourney(NetDataWriter writer,JourneyResultView journey)
        {
            writer.Put(journey.Id);PutTotals(writer,journey.Total);PutTotals(writer,journey.SinceLast);
        }

        internal static bool TryReadJourney(NetDataReader reader,int owner,out JourneyResultView journey)
        {
            journey=default;
            if(reader.AvailableBytes<JourneyBytes||reader.GetLong()!=owner||owner<=0)return false;
            if(!TryReadTotals(reader,out var total)||!TryReadTotals(reader,out var since))return false;
            if(since.Converted>total.Converted||since.Rescued>total.Rescued||since.Lost>total.Lost||since.CoresIn>total.CoresIn||
                since.CoresSpent>total.CoresSpent||since.BuildingsDestroyed>total.BuildingsDestroyed||since.SiegeWins>total.SiegeWins)return false;
            journey=new JourneyResultView(owner,total,since);return true;
        }

        private static void PutTotals(NetDataWriter writer,JourneyTotals totals)
        {
            writer.Put(totals.Converted);writer.Put(totals.Rescued);writer.Put(totals.Lost);writer.Put(totals.CoresIn);
            writer.Put(totals.CoresSpent);writer.Put(totals.BuildingsDestroyed);writer.Put(totals.SiegeWins);
        }

        private static bool TryReadTotals(NetDataReader reader,out JourneyTotals totals)
        {
            totals=default;
            long converted=reader.GetLong(),rescued=reader.GetLong(),lost=reader.GetLong(),coresIn=reader.GetLong();
            long spent=reader.GetLong(),buildings=reader.GetLong(),wins=reader.GetLong();
            if(converted<0||rescued<0||lost<0||coresIn<0||spent<0||buildings<0||wins<0)return false;
            totals=new JourneyTotals(converted,rescued,lost,coresIn,spent,buildings,wins);return true;
        }

        private static bool ReadStandings(NetDataReader reader, GameRules rules, GameplayFrame frame)
        {
            if (!Count(reader, rules.MaxPlayers, StandingHeaderBytes + sizeof(ushort) + 1, out int count)) return false;
            frame.StandingBuffer.Clear();
            int lastId = 0;
            long lastScore = long.MaxValue;
            for (int index = 0; index < count; index++)
            {
                if (reader.AvailableBytes < StandingHeaderBytes) return false;
                int player = reader.GetInt();
                long score = reader.GetLong();
                int colorId = reader.GetByte();
                if (!PlayerPalette.IsValid(colorId)) return false;
                if (player <= 0 || score < 0 || score > lastScore || score == lastScore && player <= lastId) return false;
                if (!Protocol.TryReadNickname(reader, out string nickname)) return false;
                foreach (PlayerStanding entry in frame.StandingBuffer)
                    if (entry.PlayerId == player || entry.ColorId == colorId) return false;
                frame.StandingBuffer.Add(new PlayerStanding(player, score, nickname, colorId));
                lastId = player;
                lastScore = score;
            }
            return true;
        }
        private static bool Count(NetDataReader reader,int maximum,int bytes,out int count)
        {count=0;if(reader.AvailableBytes<4)return false;count=reader.GetInt();return count>=0&&count<=maximum&&reader.AvailableBytes>=count*bytes;}
        private static void PutPoint(NetDataWriter writer,Vector2 point){writer.Put(point.X);writer.Put(point.Y);}
        private static Vector2 Point(NetDataReader reader)=>new Vector2(reader.GetFloat(),reader.GetFloat());
        private static bool ValidPoint(Vector2 point,GameRules rules)=>Protocol.Finite(point)&&point.X>=0&&point.Y>=0&&point.X<=rules.MapSize&&point.Y<=rules.MapSize;
        private static bool ValidDirection(Vector2 direction)=>Protocol.Finite(direction)&&direction.LengthSquared()<=1.001f;
        private static bool IsOwnCollector(ReadOnlySpan<BuildingView> buildings, int id, int owner)
        {
            int low = 0, high = buildings.Length - 1;
            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                BuildingView building = buildings[mid];
                if (building.Id == id) return building.OwnerId == owner && building.Kind == BuildingKind.Collector;
                if (building.Id < id) low = mid + 1;
                else high = mid - 1;
            }
            return false;
        }

        private static bool ValidAppliedCommand(int detail, float amount, GameRules rules)
        {
            switch ((CommandKind)detail)
            {
                case CommandKind.Build:
                case CommandKind.UpgradeBase:
                case CommandKind.CancelTraining:
                case CommandKind.Recall:
                case CommandKind.AcknowledgeJourney: return true;
                case CommandKind.UpgradeFacility:
                case CommandKind.Evacuate:
                case CommandKind.CancelEvacuation:
                case CommandKind.Demolish:
                case CommandKind.Split:
                case CommandKind.Formation: return amount == 0;
                case CommandKind.QuickTransfer:
                    return amount >= 1 && amount <= rules.QuickTransferCount && amount == MathF.Truncate(amount);
                default: return false;
            }
        }
    }

    /// <summary>관측 전송의 기술 상한을 넘으면 결과를 유실시키지 않고 연결을 종료하도록 알린다.</summary>
    public sealed class ReplicationOverflowException : InvalidOperationException
    {public ReplicationOverflowException():base("클라이언트 관측 대기 상한을 넘었습니다.") { }}
}
