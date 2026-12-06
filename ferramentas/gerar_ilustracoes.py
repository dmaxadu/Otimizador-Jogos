import os
# Gera as ilustrações isométricas como DrawingImage para o WPF (mesmo desenho do canvas)
C,S=0.866,0.5
def P(x,y,z): return ((x-y)*C,(x+y)*S-z)
class D:
    def __init__(s): s.items=[]; s.pts=[]
    def poly(s,pts,fill):
        g="M "+" L ".join("%.2f,%.2f"%p for p in pts)+" Z"
        s.items.append(f'<GeometryDrawing Brush="{fill}" Geometry="{g}"/>'); s.pts+=pts
    def box(s,x,y,z,w,d,h,top,left,right):
        T=[P(x,y,z+h),P(x+w,y,z+h),P(x+w,y+d,z+h),P(x,y+d,z+h)]
        L=[P(x,y+d,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x,y+d,z+h)]
        R=[P(x+w,y,z),P(x+w,y+d,z),P(x+w,y+d,z+h),P(x+w,y,z+h)]
        s.poly(L,left); s.poly(R,right); s.poly(T,top)
    def ell(s,cx,cy,cz,r,fill):
        px,py=P(cx,cy,cz)
        s.items.append(f'<GeometryDrawing Brush="{fill}"><GeometryDrawing.Geometry><EllipseGeometry Center="{px:.2f},{py:.2f}" RadiusX="{r*1.2247:.2f}" RadiusY="{r*0.7071:.2f}"/></GeometryDrawing.Geometry></GeometryDrawing>')
    def raw(s,x): s.items.append(x)
    def xaml(s,key):
        xs=[p[0] for p in s.pts]; ys=[p[1] for p in s.pts]; pad=3
        x0,y0,x1,y1=min(xs)-pad,min(ys)-pad,max(xs)+pad,max(ys)+pad
        moldura=f'<GeometryDrawing Brush="Transparent" Geometry="M {x0:.2f},{y0:.2f} L {x1:.2f},{y0:.2f} L {x1:.2f},{y1:.2f} L {x0:.2f},{y1:.2f} Z"/>'
        corpo="\n                ".join([moldura]+s.items)
        return f'''    <DrawingImage x:Key="{key}">
        <DrawingImage.Drawing>
            <DrawingGroup>
                {corpo}
            </DrawingGroup>
        </DrawingImage.Drawing>
    </DrawingImage>'''
out=[]
d=D(); d.box(0,0,0,40,40,3,'#2B2F3B','#171A22','#20242E'); d.box(6,6,3,28,28,4,'#D5DAE3','#7C8392','#A3AAB8'); d.box(13,13,7,14,6,0.6,'#FF3B4E','#B3132A','#D91F35'); out.append(d.xaml('IlustracaoProcessador'))
d=D(); d.box(0,0,0,60,24,9,'#262A35','#14161D','#1C1F28'); d.box(0,24,3,60,0.01,2,'#FF3B4E','#E0233A','#E0233A')
for cx in (15,43): d.ell(cx,12,9,8,'#0E1015'); d.ell(cx,12,9.2,6,'#2F3442'); d.ell(cx,12,9.4,2,'#FF3B4E')
out.append(d.xaml('IlustracaoPlacaVideo'))
d=D(); d.box(0,0,-3,58,4,3,'#C9A64B','#8A6D25','#A88A3A'); d.box(0,0,0,58,4,14,'#C8102E','#7A0E1C','#A0122A'); d.box(0,0.5,14,58,3,3,'#FF5A6A','#B3132A','#D91F35'); out.append(d.xaml('IlustracaoMemoria'))
d=D(); d.box(12,4,0,22,14,2,'#2B2F3B','#171A22','#20242E'); d.box(20,9,2,6,4,12,'#3A3F4D','#1C1F28','#2B2F3B'); d.box(0,12,12,46,3,30,'#3A3F4D','#0E0F14','#2B2F3B')
g=[P(2,15.01,14),P(44,15.01,14),P(44,15.01,40),P(2,15.01,40)]
geo="M "+" L ".join("%.2f,%.2f"%p for p in g)+" Z"
d.raw(f'''<GeometryDrawing Geometry="{geo}">
                    <GeometryDrawing.Brush>
                        <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                            <GradientStop Color="#8CFF3B4E" Offset="0"/>
                            <GradientStop Color="#E63A0A12" Offset="0.6"/>
                            <GradientStop Color="#FF0E0F14" Offset="1"/>
                        </LinearGradientBrush>
                    </GeometryDrawing.Brush>
                </GeometryDrawing>''')
out.append(d.xaml('IlustracaoMonitor'))
d=D(); d.box(0,0,0,60,60,2,'#1D2029','#0F1116','#171A21'); d.box(4,8,2,6,22,6,'#FF3B4E','#8F0F22','#B3132A'); d.box(18,2,2,24,6,6,'#FF3B4E','#8F0F22','#B3132A'); d.box(22,10,2,16,16,2,'#C9CED8','#6B7280','#8E95A3')
for i in range(4): d.box(44+i*3.2,8,2,1.6,26,2,'#3A3F4D','#1C1F28','#2B2F3B')
d.box(6,40,2,40,3,2,'#3A3F4D','#1C1F28','#2B2F3B'); d.box(40,42,2,12,12,3,'#B3132A','#7A0E1C','#8F0F22'); out.append(d.xaml('IlustracaoPlacaMae'))
x='''<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

    <!-- Ilustrações isométricas (geradas por ferramentas/gerar_ilustracoes.py). Vetoriais: nítidas em qualquer tamanho. -->

'''+"\n\n".join(out)+'\n\n</ResourceDictionary>\n'
open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'OtimizadorJogos', 'Temas', 'Ilustracoes.xaml'), 'w', encoding='utf-8').write(x)
print("Ilustracoes.xaml gerado")
