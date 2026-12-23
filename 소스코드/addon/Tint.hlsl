// Display-only high contrast aid. Compare the two images around one verified draw.
// Samples that were not changed by this draw must never be painted.
cbuffer UserOptions : register(b0){
    float3 early; float earlyLevel;
    float3 full; float strength;
};
float4 MainVS(uint vertex : SV_VertexID) : SV_Position {
    return float4(vertex==2 ? 3 : -1, vertex==1 ? 3 : -1, 0, 1);
}
#ifndef N
#define N 1
#endif
#if N > 1
Texture2DMS<float4,N> beforeTex : register(t0);
Texture2DMS<float4,N> afterTex : register(t1);
#define FETCH(t,q,i) t.Load(q,i)
#else
Texture2D<float4> beforeTex : register(t0);
Texture2D<float4> afterTex : register(t1);
#define FETCH(t,q,i) t.Load(int3(q,0))
#endif
float cue(float3 d)
{
    return min(d.r-d.g,d.r-d.b);
}
float tap(int2 q,uint sampleID)
{
    return cue(FETCH(afterTex,q,sampleID).rgb-FETCH(beforeTex,q,sampleID).rgb);
}
float4 MainPS(float4 pos:SV_Position
#if N > 1
, uint sampleID:SV_SampleIndex
#endif
):SV_Target
{
#if N==1
    const uint sampleID=0;
#endif
    int2 p=int2(pos.xy);
    float3 a=FETCH(beforeTex,p,sampleID).rgb;
    float4 b=FETCH(afterTex,p,sampleID);
    float3 delta=b.rgb-a;
    float hit=cue(delta);
    // Reject untouched geometry, blue/green signs, and neutral changes.
    // Use red excess, not R alone. Alpha blending can darken all three channels.
    [branch] if(hit < 0.002 || b.r < 0.003 || (delta.r < -0.5 * hit && b.r < b.g)) discard;

    // A short cross spans the space between dots. Measure the actual fill
    // locally so holes do not turn into a false preview or a solid region.
    int stepPx=2;
    int2 x=int2(stepPx,0), y=int2(0,stepPx);
    float4 ring=float4(tap(p+x,sampleID),tap(p-x,sampleID),tap(p+y,sampleID),tap(p-y,sampleID));
    float peak=max(hit,max(max(ring.x,ring.y),max(ring.z,ring.w)));
    float filled=smoothstep(0.078,0.185,peak);
    float3 rgb=lerp(early*earlyLevel,full,filled);
    float detail=saturate(hit / max(peak,0.026));
    float shading=lerp(0.42+0.58*detail,0.20+0.80*smoothstep(0.10,0.67,detail),filled);
    float3 target=rgb*rgb*shading;
    return float4(lerp(b.rgb,target,strength*smoothstep(0.002,0.010,hit)),b.a);
}

