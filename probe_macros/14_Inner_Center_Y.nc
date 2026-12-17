' Mode: Inner Center Y (Slot / Pocket)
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
G92 Y0

' Probe -Y wall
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
#23=#SSCURWORKCOOR1
G91 G01 Y=#6 F=#5
G90

' Probe +Y wall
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
#24=#SSCURWORKCOOR1
G91 G01 Y=-#6 F=#5
G90

' Move to center Y and zero
#25=(#23+#24)/2
G90 G01 Y=#25 F=#5
G92 Y0
M30
