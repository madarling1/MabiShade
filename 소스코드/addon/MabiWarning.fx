// MabiShade 1.5 | ReShade 6.9.1 | D3D11
// Color controls for the companion add-on. No full-screen color replacement.
// The tiny private pass keeps the game framebuffer untouched.
uniform float3 MW_Early <
    ui_label = "Preview color";
    ui_type = "color";
    ui_tooltip = "Color for the dim warning before it fills. Adjust its brightness below.";
> = float3(1.0, 0.94, 0.02);
uniform float3 MW_Full <
    ui_label = "Active color";
    ui_type = "color";
    ui_tooltip = "Color for the part that has filled in.";
> = float3(1.0, 0.95, 0.015);
uniform float MW_Level <
    ui_label = "Preview brightness"; ui_type = "slider"; ui_min = 0.18; ui_max = 1.0; ui_step = 0.01;
> = 0.60;
uniform float MW_Strength <
    ui_label = "Strength"; ui_type = "slider"; ui_min = 0.0; ui_max = 1.0; ui_step = 0.01;
> = 1.0;
uniform bool MW_Shared <
    ui_label = "All warning shapes";
    ui_tooltip = "Enable the rectangle, circle and arc shaders for every encounter. Uncheck to use the original measured rectangles only.";
> = true;
texture2D MW_Controls { Width = 1; Height = 1; Format = RGBA8; };
void MW_VS(uint id : SV_VertexID, out float4 position : SV_Position)
{
    float2 uv = float2(id == 2 ? 2.0 : 0.0, id == 1 ? 2.0 : 0.0);
    position = float4(uv * float2(2.0, -2.0) + float2(-1.0,1.0),0.0,1.0);
}
float4 MW_ControlsPS(float4 pos : SV_Position) : SV_Target
{
    return float4(lerp(MW_Early * MW_Level, MW_Full, MW_Strength), MW_Shared ? 1.0 : 0.5);
}
technique MabiWarning <
    ui_label = "MabiShade";
    ui_tooltip = "MabiShade must be running in the system tray to apply the color filter.";
>
{
    pass Controls { VertexShader = MW_VS; PixelShader = MW_ControlsPS; RenderTarget = MW_Controls; }
}

