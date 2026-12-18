' ============================================================
' NcStudio 5.5.60 - 3D Probe Macro (XY + Z, 1.5mm Z travel safe)
' Mode: 3D Outer Corner Front-Left (X- Y- Z0)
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
M801 "|M|Probe start: 3D Outer Corner Front-Left (X- Y- Z0)"
G90
' Start ABOVE part near corner (5-15mm inside from both edges)
#7=8.0
#8=15.0
G92 X0 Y0

G906
#40=#SSCURWORKCOOR2
G04 P10
M802 P196609
G04 P10
G904 Z=#13 K0 H1
G04 P50
G904 Z=-#14 K0 H0
G04 P10
M802 P196608
G04 P10
G91 G01 Z=-#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 Z=#14 K0 H1
G04 P50
G904 Z=-10 K0 H0
G04 P10
M802 P196608
G04 P10
G906
IF(ABS(#SSCURWORKCOOR2-#40)>#41) M801 "|E|PROBE OUT OF RANGE!"; M00;
G92 Z0
G90 G01 Z=#16 F=#17

G91 G01 X=-(#8+10) F=#5
G90 G01 Z=-#7 F=#17
G906
#40=#SSCURWORKCOOR0
G04 P10
M802 P196609
G04 P10
G904 X=#3 I0 P1
G04 P50
G904 X=-#4 I0 P0
G04 P10
M802 P196608
G04 P10
G91 G01 X=-#6 F=#5
G04 P10
M802 P196609
G04 P10
G904 X=#4 I0 P1
G04 P50
G904 X=-15 I0 P0
G04 P10
M802 P196608
G04 P10
G906
IF(ABS(#SSCURWORKCOOR0-#40)>#41) M801 "|E|PROBE OUT OF RANGE!"; M00;
G92 X=-#2
G91 G01 X=-#6 F=#5
G90 G01 Z=#16 F=#17

G90 G01 X=#8 F=#5
G91 G01 Y=-(#8+10) F=#5
G90 G01 Z=-#7 F=#17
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
G90 G01 Z=#16 F=#17
G90 G01 X0 Y0 F=#5
M801 "|M|Probe OK"
M30
