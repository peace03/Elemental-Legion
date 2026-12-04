using Xunit;

namespace ElementalLegion.Tests;

/// <summary>실제 소켓과 벽시계 시한을 쓰는 통합 테스트는 CPU 경쟁에 시한이 밀리므로 다른 테스트가 끝난 뒤 단독으로 실행한다.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealTimeNetworkCollection
{
    public const string Name = "실시간 네트워크";
}
