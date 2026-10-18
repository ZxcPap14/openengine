cbuffer Camera : register(b0)
{
    row_major float4x4 ViewProjection;
};

struct VSInput
{
    float2 Position : POSITION;
    float2 Uv : TEXCOORD0;
    float4 Color : COLOR0;
};

struct PSInput
{
    float4 Position : SV_POSITION;
    float2 Uv : TEXCOORD0;
    float4 Color : COLOR0;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    output.Position = mul(float4(input.Position, 0.0f, 1.0f), ViewProjection);
    output.Uv = input.Uv;
    output.Color = input.Color;
    return output;
}

Texture2D SpriteTexture : register(t0);
SamplerState SpriteSampler : register(s0);

float4 PSMain(PSInput input) : SV_TARGET
{
    return SpriteTexture.Sample(SpriteSampler, input.Uv) * input.Color;
}
