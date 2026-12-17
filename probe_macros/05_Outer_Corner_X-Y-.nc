' Mode: Outer Corner Front-Left (X- Y-)
' Position stylus OUTSIDE the corner at working Z height (5-10mm from both edges)
' ============================================================
' NcStudio 5.5.60 - 2D Probe Macro (NO Z PROBING)
' Probe: CNC-Logic (NC: hit=0, release=1, Port 0)
' ============================================================
#1=2.0   ' Stylus ball diameter (mm)
#2=#1/2  ' Ball radius (mm)
#3=150   ' Fast probe speed (mm/min)
#4=25    ' Slow probe speed (mm/min)
#5=500   ' Rapid/travel feedrate (mm/min)
#6=2.0   ' Retract distance after touch (mm)

' Safety: stop spindle if running
G906
IF(#SSOUTPORT24) M5; G04 P3000;
G90
#8=15.0  ' Shift along edge to clear corner (mm)

' Step 1: Move along Y to face X edge
G91 G01 Y=#8 F=#5
G90
G04 P10
M802 P196609
G04 P10
G904 X=#3 I0 P0
G04 P50
G904 X=-#4 I0 P1
G04 P10
M802 P196608
G04 P10
G91 G01 X=-#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 X=#4 I0 P0
G04 P50
G904 X=-15 I0 P1
G04 P10
M802 P196608
G04 P10
G906
G92 X=-#2
G91 G01 X=-#6 F=#5

' Step 2: Return past corner and move along X to face Y edge
G91 G01 Y=-#8 F=#5
G90 G01 X=#8 F=#5
G04 P10
M802 P196609
G04 P10
G904 Y=#3 J0 Q0
G04 P50
G904 Y=-#4 J0 Q1
G04 P10
M802 P196608
G04 P10
G91 G01 Y=-#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 Y=#4 J0 Q0
G04 P50
G904 Y=-15 J0 Q1
G04 P10
M802 P196608
G04 P10
G906
G92 Y=-#2
G91 G01 Y=-#6 F=#5
G90
M30
