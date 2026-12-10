using System.Diagnostics;
using ElementalLegion.Server;
using ElementalLegion.Shared.Net;
using Xunit;

namespace ElementalLegion.Tests;

/// <summary>실제 UDP에서 초기 상태·양성·집결·플레이어 격리와 종료 초기화를 검사한다.</summary>
[Collection(RealTimeNetworkCollection.Name)]
public sealed class M3UdpTests
{
    [Theory]
    [InlineData("life")]
    [InlineData("fire")]
    [InlineData("water")]
    public void TwoDemoClientsReceivePrivateStateAndTrainThroughTheSameServerAdmission(string trainedElement)
    {
        var data=GameRulesTests.Data();var rules=GameRulesTests.Rules();var settings=new NetworkSettings(data);
        using var host=new UdpGameServer(rules,settings,"m3-demo");host.Start(0);
        using var first=new ClientConnection(rules,settings);using var second=new ClientConnection(rules,settings);
        int fire = rules.ElementIndex("fire"), target = rules.ElementIndex(trainedElement);
        first.Connect("127.0.0.1",host.Port,fire);second.Connect("127.0.0.1",host.Port,rules.ElementIndex("water"));
        Pump(()=>first.State==ConnectionState.Connected&&second.State==ConnectionState.Connected&&first.Gameplay.State.Tick>=0&&second.Gameplay.State.Tick>=0,host,first,second);
        Assert.Equal(first.PlayerId,first.Gameplay.State.PlayerId);Assert.Equal(second.PlayerId,second.Gameplay.State.PlayerId);
        Assert.All(first.Gameplay.State.Buildings.ToArray(),building=>Assert.Equal(first.PlayerId,building.OwnerId));
        Assert.Equal(fire, first.Gameplay.State.MainElement);
        long initialCores = first.Gameplay.State.CoreBalance;
        // 4번 분대 대장도 집결 대상이지만 일반 원소를 먼저 보내므로, 대장을 뺀 대기 원소만 집결시킨다.
        int reserves = first.Gameplay.State.WaitingGarrisonCount - 1;
        first.SendTrain(1,target);if(reserves>0)first.SendRally(2,1,reserves);
        Pump(()=>first.Gameplay.State.TrainingLanes[(int)rules.Elements[target].Group].Element==target,host,first,second);
        // 주력 원소(불)는 반값이다.
        Assert.Equal(initialCores - rules.TrainingCost(target, fire), first.Gameplay.State.CoreBalance);
        Assert.False(second.Gameplay.State.IsTraining);
        Pump(()=>first.Gameplay.State.TrainedCount==1,host,first,second);
        Assert.Equal(0,second.Gameplay.State.TrainedCount);Assert.Equal(1,host.GetGameplayReport(first.PlayerId).Trained);
        // 4번 분대 대장(시작 수비 원소)은 집결시키지 않았으므로 대기 수에 남는다.
        Assert.Equal(2, first.Gameplay.State.WaitingGarrisonCount);
        Assert.Equal(0, first.Gameplay.State.RallyingCount);
        first.SendRally(3,1,1);
        Pump(() => first.Gameplay.State.RallyingCount == 1, host, first, second);
        Assert.Equal(1, first.Gameplay.State.WaitingGarrisonCount);
        Assert.Equal(0, second.Gameplay.State.RallyingCount);
        first.Disconnect();Assert.Equal(-1,first.Gameplay.State.Tick);Assert.False(first.Fog.Ready);
    }
    private static void Pump(Func<bool> done,UdpGameServer host,params ClientConnection[] clients)
    {
        var timer=Stopwatch.StartNew();while(!done()&&timer.Elapsed.TotalSeconds<10)
        {host.Poll();host.Step();foreach(var client in clients)client.Poll();Thread.Sleep(1);}
        Assert.True(done(),"M3 UDP 통합 검사가 제한 시간 안에 완료되지 않았습니다.");
    }
}
