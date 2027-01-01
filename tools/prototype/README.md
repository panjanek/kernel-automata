# v2 prototype (throwaway)

Evidence for `../../docs/DESIGN.md`: a headless engine, a replay of v1's dispatch sequence for comparison, and the
experiments quoted in the design. Not the v2 application; only `Engine.cs` is meant to be carried over, after cleanup.

    dotnet build -c Release
    ./bin/Release/net8.0/proto.exe test                                   # FFT engine vs direct convolution
    ./bin/Release/net8.0/proto.exe v1bench                                # v1 timing
    ./bin/Release/net8.0/proto.exe bench                                  # new engine timing
    ./bin/Release/net8.0/proto.exe replay ../../v1/patterns out 2000         # all v1 recipes
    ./bin/Release/net8.0/proto.exe search random 1,2,3 192 1600 out 1     # random search
    ./bin/Release/net8.0/proto.exe search mutate 2 384 1600 out 7 ../../v1/patterns
    ./bin/Release/net8.0/proto.exe scale ../../v1/patterns hoppers,swirls out 1000
    ./bin/Release/net8.0/proto.exe chiral ../../v1/patterns hoppers,hoppers2 out 1500 12 0,1,-1,3,-3,8,-8
    ./bin/Release/net8.0/proto.exe det ../../v1/patterns hoppers,mitosis2 2000
