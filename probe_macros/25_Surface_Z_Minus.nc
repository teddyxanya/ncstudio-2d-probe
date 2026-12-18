' Mode: Surface Z- (Height / Z0, safe for 1.5mm Z stroke)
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
#8=200   ' Z move feedrate (mm/min)
#15=0.0  ' Z surface coordinate / gauge height (mm)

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
G92 Z=#15
G91 G01 Z=#16 F=#8
G90
M30
