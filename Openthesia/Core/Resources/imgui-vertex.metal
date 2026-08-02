#include <metal_stdlib>
using namespace metal;

struct VertexIn
{
    float2 position [[attribute(0)]];
    float2 texCoord [[attribute(1)]];
    float4 color [[attribute(2)]];
};

struct PixelIn
{
    float4 position [[position]];
    float2 texCoord;
    float4 color;
};

// Buffer 1: the vertex buffer occupies buffer 0 under ResourceBindingModel.Default.
vertex PixelIn VS(VertexIn input [[stage_in]], constant float4x4 &projection [[buffer(1)]])
{
    PixelIn output;
    output.position = projection * float4(input.position, 0, 1);
    output.texCoord = input.texCoord;
    output.color = input.color;
    return output;
}
