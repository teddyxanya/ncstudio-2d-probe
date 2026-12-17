' Mode: Inner Center X (Slot / Pocket)
' Position stylus inside slot at working Z height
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
G92 X0

' Probe -X wall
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
#20=#SSCURWORKCOOR0
G91 G01 X=#6 F=#5
G90

' Probe +X wall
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
#21=#SSCURWORKCOOR0
G91 G01 X=-#6 F=#5
G90

' Move to center X and zero
#22=(#20+#21)/2
G90 G01 X=#22 F=#5
G92 X0
M30
