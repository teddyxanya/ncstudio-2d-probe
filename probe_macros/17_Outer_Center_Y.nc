' ============================================================
' NcStudio 5.5.60 - 3D Probe Macro (XY + Z, 1.5mm Z travel safe)
' Mode: Outer Center Y (Workpiece / Boss)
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
M801 "|M|Probe start: Outer Center Y (Workpiece / Boss)"
G90
#7=8.0
#11=40.0
#12=10.0
#31=(#11/2)+#12
G92 Y0

G90 G01 Y=-#31 F=#5
G91 G01 Z=-#7 F=#17
G90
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
#23=#SSCURWORKCOOR1
G91 G01 Y=-#6 F=#5
G91 G01 Z=#7 F=#17
G90

G90 G01 Y=#31 F=#5
G91 G01 Z=-#7 F=#17
G90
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
#24=#SSCURWORKCOOR1
G91 G01 Y=#6 F=#5
G91 G01 Z=#7 F=#17
G90

#25=(#23+#24)/2
G90 G01 Y=#25 F=#5
G92 Y0
M801 "|M|Probe OK"
M30
