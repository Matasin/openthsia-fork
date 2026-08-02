#include <metal_stdlib>
using namespace metal;

struct PixelIn
{
    float4 position [[position]];
    float2 texCoord;
    float4 color;
};

fragment float4 FS(
    PixelIn input [[stage_in]],
    texture2d<float> mainTexture [[texture(0)]],
    sampler mainSampler [[sampler(0)]])
{
    return input.color * mainTexture.sample(mainSampler, input.texCoord);
}
