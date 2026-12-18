' Mode: Outer Center XYZ (Find top Z=0, then X0 Y0 center)
' ============================================================
' NcStudio 5.5.60 - 3D Probe Macro (XY + Z, 1.5mm Z travel safe)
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

' Safety: stop spindle if running
G906
IF(#SSOUTPORT24) M5; G04 P3000;
G90
#7=8.0   ' Z drop depth below Z=0 surface (mm)
#8=200   ' Z move feedrate (mm/min)
#10=40.0 ' Approx workpiece width X (mm)
#11=40.0 ' Approx workpiece width Y (mm)
#12=10.0 ' Side clearance outside part (mm)
#30=(#10/2)+#12
#31=(#11/2)+#12

G92 X0 Y0

' === STEP 0: Find Z=0 on top surface ===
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
G92 Z0
G90 G01 Z=#16 F=#8

' === OUTER X ===
G90 G01 X=-#30 F=#5
G90 G01 Z=-#7 F=#8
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
#20=#SSCURWORKCOOR0
G91 G01 X=-#6 F=#5
G90 G01 Z=#16 F=#8

G90 G01 X=#30 F=#5
G90 G01 Z=-#7 F=#8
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
#21=#SSCURWORKCOOR0
G91 G01 X=#6 F=#5
G90 G01 Z=#16 F=#8

#22=(#20+#21)/2
G90 G01 X=#22 F=#5
G92 X0

' === OUTER Y ===
G90 G01 Y=-#31 F=#5
G90 G01 Z=-#7 F=#8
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
#23=#SSCURWORKCOOR1
G91 G01 Y=-#6 F=#5
G90 G01 Z=#16 F=#8

G90 G01 Y=#31 F=#5
G90 G01 Z=-#7 F=#8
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
#24=#SSCURWORKCOOR1
G91 G01 Y=#6 F=#5
G90 G01 Z=#16 F=#8

#25=(#23+#24)/2
G90 G01 Y=#25 F=#5
G92 Y0
M30
