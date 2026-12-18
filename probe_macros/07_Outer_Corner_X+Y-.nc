' ============================================================
' NcStudio 5.5.60 - 3D Probe Macro (XY + Z, 1.5mm Z travel safe)
' Mode: Outer Corner Front-Right (X+ Y-)
' Signal: Port 0, Hit=1, Release=0 (Inverted input in NcStudio)
' ============================================================
#1=2.0   ' Stylus ball diameter (mm)
#2=#1/2  ' Ball radius (mm)
#3=150   ' XY fast probe speed (mm/min)
#4=25    ' XY slow probe speed (mm/min)
#5=500   ' XY travel feedrate (mm/min)
#6=2.0   ' Retract distance after touch (mm)
#13=80   ' Z fast probe speed (mm/min, safe for 1.5mm stroke)
#14=15   ' Z slow probe speed (mm/min)
#16=5.0  ' Safe Z height above surface (mm)
#17=200  ' Z travel feedrate (mm/min)
#41=30   ' Max allowed probe stroke before M00 alarm (mm)

' Safety: stop spindle if running
G906
IF(#SSOUTPORT24) M5; G04 P3000;
M801 "|M|Probe start: Outer Corner Front-Right (X+ Y-)"
G90
#8=15.0  ' Shift along edge to clear corner (mm)

G91 G01 Y=#8 F=#5
G90
G906
#40=#SSCURWORKCOOR0
G04 P10
M802 P196609
G04 P10
G904 X=-#3 I0 P1
G04 P50
G904 X=#4 I0 P0
G04 P10
M802 P196608
G04 P10
G91 G01 X=#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 X=-#4 I0 P1
G04 P50
G904 X=15 I0 P0
G04 P10
M802 P196608
G04 P10
G906
IF(ABS(#SSCURWORKCOOR0-#40)>#41) M801 "|E|PROBE OUT OF RANGE!"; M00;
G92 X=#2
G91 G01 X=#6 F=#5

G91 G01 Y=-#8 F=#5
G90 G01 X=-#8 F=#5
G906
#40=#SSCURWORKCOOR1
G04 P10
M802 P196609
G04 P10
G904 Y=#3 J0 Q1
G04 P50
G904 Y=-#4 J0 Q0
G04 P10
M802 P196608
G04 P10
G91 G01 Y=-#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 Y=#4 J0 Q1
G04 P50
G904 Y=-15 J0 Q0
G04 P10
M802 P196608
G04 P10
G906
IF(ABS(#SSCURWORKCOOR1-#40)>#41) M801 "|E|PROBE OUT OF RANGE!"; M00;
G92 Y=-#2
G91 G01 Y=-#6 F=#5
G90
M801 "|M|Probe OK"
M30
