// SDF text sampling: same vertex stage as sprite.hlsl, but the pixel stage reads the red
// channel as a normalized signed distance (0.5 = glyph edge, baked range around it) and
// derives alpha from a screen-space smoothstep, so glyphs stay anti-aliased at any scale.
// RGB and alpha of the vertex color tint the result.

Texture2D SpriteTexture : register(t0);
SamplerState SpriteSampler : register(s0);

struct PSInput
{
    float4 Position : SV_POSITION;
    float2 Uv : TEXCOORD0;
    float4 Color : COLOR0;
};

float4 PSMain(PSInput input) : SV_TARGET
{
    float distance = SpriteTexture.Sample(SpriteSampler, input.Uv).r;
    float width = fwidth(distance);
    float alpha = smoothstep(0.5f - width, 0.5f + width, distance);
    return float4(input.Color.rgb, input.Color.a * alpha);
}
