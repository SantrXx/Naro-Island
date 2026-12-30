using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Naro
{
    internal sealed class CatNotch : FrameworkElement
    {
        private const double RestHalfWidth = 75;
        public const double FaceBand = 59;
        public const double CompactNoticeTop = 5;
        public const double CompactNoticeBottom = 80;
        public const double NoticeBottom = 134;
        public const double NoticeWidth = 388;

        private static readonly DependencyProperty LidProperty = VisualNumber("Lid", 1, false);
        private static readonly DependencyProperty EarProperty = VisualNumber("Ear", 0, true);
        private static readonly DependencyProperty BreathProperty = VisualNumber("Breath", 0, true);
        // Keep the animated face separate from the panel-sized background.
        private readonly DrawingVisual face = new DrawingVisual();
        private readonly TranslateTransform pupils = new TranslateTransform();
        private static readonly DependencyProperty Tilt=VisualNumber("Tilt",0,false);
        private static readonly DependencyProperty Tongue=VisualNumber("Tongue",0,false);
        private static readonly DependencyProperty Flick=VisualNumber("Flick",0,false);
        private static readonly Brush Ink=new SolidColorBrush(Color.FromRgb(11,10,18));
        private Brush Tile=Brushes.Lavender;
        internal void SetTile(Brush tile){Tile=tile;UpdateFace();}
        private static readonly Brush Pink=new SolidColorBrush(Color.FromRgb(255,60,78));
        private static readonly Pen Smile=Line(Colors.White,3.4);
        private static readonly Geometry Nose=Geometry.Parse("M59 76H69L64 82Z");
        private static readonly Geometry Mouth=Geometry.Parse("M56 84C58 87 63 86 64 81C65 86 70 87 72 84");
        private static readonly Geometry Happy=Geometry.Parse("M-11 2Q0 -10 11 2");
        private static readonly Geometry Head=Geometry.Parse("M16 73Q16 32 64 33Q112 32 112 73C112 96 92 107 64 107C36 107 16 96 16 73Z");
        private static readonly Geometry Ear=Geometry.Parse("M16 73C16 56 19 32 22 22C24 16 28 17 33 21L58 43L36 66Z");
        private static readonly Point[] SmoothProfile =
        {
            new Point(0, 0), new Point(-7, 0), new Point(-11, 4), new Point(-11, 12),
            new Point(-11, 20), new Point(-11, 21), new Point(-12, 24),
            new Point(-13, 30), new Point(-18, 33), new Point(-26, 33), new Point(-40, 33),
            new Point(0, 33), new Point(0, 33)
        };
        private Geometry outline = Geometry.Empty;
        private double open, notice;
        private Point gazeTarget;

        public CatNotch()
        {
            IsHitTestVisible = false;
            AddVisualChild(face);
            SizeChanged += (s, e) => UpdateOutline();
        }

        protected override int VisualChildrenCount { get { return 1; } }
        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return face;
        }

        public Geometry Outline { get { return outline; } }
        public event EventHandler OutlineChanged;

        private static DependencyProperty VisualNumber(string name, double initial, bool reshape)
        {
            return DependencyProperty.Register(name, typeof(double), typeof(CatNotch),
                new PropertyMetadata(initial, (s, e) => {
                    var cat = (CatNotch)s;
                    if(reshape && (cat.open>=1 || cat.notice>=1))return;
                    if (reshape) cat.UpdateOutline();
                    else cat.UpdateFace();
                }));
        }

        public void SetSurface(double panel, double notification, bool noticeCat = false)
        {
            if (open == panel && notice == notification && showNoticeCat == noticeCat) return;
            showNoticeCat = noticeCat;
            open = panel;
            notice = notification;
            UpdateOutline();
        }

        private double crownScale=1;
        private bool invisible, smoothCrown, showNoticeCat;
        private string badge="";
        public void Configure(double scale, bool hide, bool smooth = false)
        {
            crownScale = scale;
            invisible = hide;
            smoothCrown = smooth;
            UpdateOutline();
        }
        public void Badge(string text)
        {
            if(badge!=text){
                badge=text;
                if(!invisible && Math.Max(open,notice)<.32) InvalidateVisual();
            }
        }
        public bool Contains(Point point) { return outline.FillContains(point); }

        public bool OverCrown(Point point)
        {
            // The hidden notch uses a fixed activation strip, independent of the animated outline.
            if (invisible) return point.Y >= 0 && point.Y < 3 &&
                Math.Abs(point.X - ActualWidth / 2) <= RestHalfWidth * crownScale;
            return point.Y >= 0 && point.Y <= 49*crownScale && Math.Abs(point.X - ActualWidth / 2) <= RestHalfWidth*crownScale
                && Contains(point);
        }

        private readonly Point[] leftSide=new Point[13],rightSide=new Point[13];
        private void UpdateOutline()
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            double flex = (double)GetValue(EarProperty);
            double breath = (double)GetValue(BreathProperty);
            // A hidden crown has no resting silhouette. Grow directly from the
            // top edge, including when a reveal reverses or a notification opens.
            double restWeight = invisible ? 0 : (1 - open) * (1 - notice);
            double noticeWeight = (1 - open) * notice;
            double centre = ActualWidth / 2;
            double restHalf = invisible ? 0 : Math.Min(centre, RestHalfWidth + breath * .45);
            double noticeHalf = Math.Min(centre, NoticeWidth / 2);
            double panelHeight = Math.Max(NoticeBottom, ActualHeight - 4);
            double spread = 1 - Math.Pow(1 - open, 4);
            double narrowHalf = restHalf * (1 - notice) + noticeHalf * notice;
            double half = narrowHalf * (1 - spread) + centre * spread;
            double bottom = (showNoticeCat ? NoticeBottom : CompactNoticeBottom) * noticeWeight + panelHeight * open;
            double surface = invisible ? Math.Min(1, Math.Min(half / 64, bottom / 78)) : noticeWeight + open;
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                var left = leftSide;
                var right = rightSide;
                double originalWeight = smoothCrown ? 0 : restWeight;
                DrawHalf(left, -1, Math.Max(0, -flex), centre, half, originalWeight, surface, bottom, breath);
                DrawHalf(right, 1, Math.Max(0, flex), centre, half, originalWeight, surface, bottom, breath);
                if (smoothCrown && restWeight > 0)
                {
                    ApplySmoothProfile(left, -1, Math.Max(0, -flex), restWeight, breath);
                    ApplySmoothProfile(right, 1, Math.Max(0, flex), restWeight, breath);
                }
                g.BeginFigure(left[0], true, true);
                g.LineTo(right[0], true, false);
                for (int i = 1; i <= 10; i += 3)
                    g.BezierTo(right[i], right[i + 1], right[i + 2], true, true);
                for (int i = 11; i >= 2; i -= 3)
                    g.BezierTo(left[i], left[i - 1], left[i - 2], true, true);
            }
            if (!invisible)
            {
                double scale = 1 + (crownScale-1)*Math.Pow(restWeight,8);
                geometry.Transform=new ScaleTransform(Math.Min(centre/half,scale),1+(scale-1)*.65,centre,0);
            }
            geometry.Freeze();
            outline = invisible && bottom<=0 ? Geometry.Empty : geometry;
            UpdateFace();
            InvalidateVisual();
            if (OutlineChanged != null) OutlineChanged(this, EventArgs.Empty);
        }

        private static void DrawHalf(Point[] side, int sign, double flex, double centre, double half,
            double rest, double surface, double bottom, double breath)
        {
            side[0] = new Point(centre + sign * half, 0);
            side[1] = HalfPoint(sign, centre, half, rest, surface, -4, 1, -6, surface);
            side[2] = HalfPoint(sign, centre, half, rest, surface, -5, 11, -9, 8 * surface);
            side[3] = HalfPoint(sign, centre, half, rest, surface, -10, 23 + breath, -9, 19 * surface);
            side[4] = HalfPoint(sign, centre, half, rest, surface, -14, 33 + breath, -9, 38 * surface);
            side[5] = HalfPoint(sign, centre, half, rest, surface, -22 - flex, 41 + breath - flex, -9, bottom - 34 * surface);
            side[6] = HalfPoint(sign, centre, half, rest, surface, -28 - flex, 43 + breath - flex, -9, bottom - 23 * surface);
            side[7] = HalfPoint(sign, centre, half, rest, surface, -32 - flex, 44 + breath - flex, -9, bottom - 8 * surface);
            side[8] = HalfPoint(sign, centre, half, rest, surface, -36, 34 + breath, -18, bottom);
            side[9] = HalfPoint(sign, centre, half, rest, surface, -42, 30 + breath, -31, bottom);
            side[10] = HalfPoint(sign, centre, half, rest, surface, -47, 28 + breath, -42, bottom);
            side[11] = new Point(centre + sign * Math.Min(19,half-42*surface), (31 + breath) * rest + bottom);
            side[12] = new Point(centre, (31 + breath) * rest + bottom);
        }

        private static void ApplySmoothProfile(Point[] side, int sign, double twitch, double weight, double breath)
        {
            for (int i = 1; i < side.Length; i++)
            {
                var point = SmoothProfile[i];
                double bend = i >= 7 && i <= 9 ? twitch : 0;
                double rise = i >= 6 ? breath : 0;
                side[i].Offset(sign * (point.X - bend) * weight, (point.Y + rise) * weight);
            }
        }

        private static Point HalfPoint(int sign, double centre, double half, double rest, double surface,
            double restX, double restY, double sheetX, double sheetY)
        {
            return new Point(centre + sign * (half + restX * rest + sheetX * surface),
                restY * rest + sheetY);
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double phase=Math.Max(open,notice);
            if(invisible && phase<=0) return;
            drawing.DrawGeometry(Brushes.Black, null, outline);

            if(!invisible && badge.Length>0 && phase<.32){
                drawing.PushClip(outline);
                drawing.PushOpacity(1-phase/.32);
                var text=new FormattedText(badge,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),Math.Min(16,13*Math.Sqrt(crownScale)),Brushes.White,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                text.MaxTextWidth=106*crownScale; text.MaxLineCount=1; text.Trimming=TextTrimming.CharacterEllipsis;
                text.TextAlignment=TextAlignment.Center;
                drawing.DrawText(text,new Point((ActualWidth-text.MaxTextWidth)/2,Math.Max(0,(30*(1+(crownScale-1)*.65)-text.Height)/2)));
                drawing.Pop(); drawing.Pop();
            }
        }

        private void UpdateFace()
        {
            using (var drawing = face.RenderOpen()) DrawFace(drawing);
        }

        private void DrawFace(DrawingContext drawing)
        {
            double look = Math.Max(open, showNoticeCat ? notice * .82 : 0);
            double visibility = look * (1 - Math.Min(1,notice*2)*open);
            if (visibility <= .01) return;
            double centre = ActualWidth / 2;
            double eyeY = 25 + 4 * visibility;
            double lid = (double)GetValue(LidProperty);
            drawing.PushClip(outline);
            drawing.PushOpacity(visibility);
            drawing.PushTransform(new TranslateTransform(centre,eyeY+2));
            drawing.PushTransform(new ScaleTransform(.403,.403));
            drawing.PushTransform(new TranslateTransform(-64,-64));
            drawing.DrawRoundedRectangle(Tile,null,new Rect(2,2,124,124),32,32);
            drawing.PushTransform(new RotateTransform((double)GetValue(Tilt),64,70));
            double ear=(double)GetValue(Flick);
            for(int i=0;i<2;i++){
                if(i==1)drawing.PushTransform(new ScaleTransform(-1,1,64,64));
                drawing.PushTransform(new RotateTransform(-Math.Max(0,i==0?ear:-ear),33,51));
                drawing.DrawGeometry(Ink,null,Ear);
                drawing.Pop();if(i==1)drawing.Pop();
            }
            drawing.DrawGeometry(Ink,null,Head);
            DrawEye(drawing,44,65,lid);
            DrawEye(drawing,84,65,lid);
            double tongue=(double)GetValue(Tongue);
            if(tongue>.01)drawing.DrawRoundedRectangle(Pink,null,new Rect(58,84,12,14*tongue),6,6);
            drawing.DrawGeometry(Brushes.White,null,Nose);
            drawing.DrawGeometry(null,Smile,Mouth);
            for(int i=0;i<6;i++)drawing.Pop();
        }

        private static Pen Line(Color color, double thickness)
        {
            var line = new Pen(new SolidColorBrush(color), thickness)
            {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            line.Freeze();
            return line;
        }

        private void DrawEye(DrawingContext drawing, double x, double y, double lid)
        {
            drawing.PushTransform(new TranslateTransform(x,y));
            double blend=Math.Min(1,Math.Max(0,(.35-lid)*4));
            drawing.PushOpacity(1-blend);
            var shape=new EllipseGeometry(new Point(),12.5,12.5*lid);
            drawing.DrawGeometry(Brushes.White,null,shape);
            drawing.PushClip(shape);
            drawing.PushTransform(pupils);
            var p=new Point(1.3,0);
            drawing.DrawEllipse(Ink,null,p,6.6,9);
            drawing.DrawEllipse(Brushes.White,null,new Point(p.X+2,p.Y-5),2,2);
            drawing.Pop();
            drawing.Pop();drawing.Pop();
            drawing.PushOpacity(blend);drawing.DrawGeometry(null,Smile,Happy);drawing.Pop();drawing.Pop();
        }

        public void Blink(bool slow=false){Play(LidProperty,1,slow?.02:.12,slow?660:135);}
        public void Gesture(int index){
            switch(index%6){
                case 0: Play(Flick,0,14,240);break;
                case 1: Blink(true);break;
                case 2: Play(Tilt,0,10,760);break;
                case 3: Play(Flick,0,-13,280);break;
                case 4: Play(Tongue,0,1,475);Play(Tilt,0,-6,610);break;
                case 5: Blink();break;
            }
        }

        public void Twitch(bool left)
        {
            Play(EarProperty, 0, left ? -3.8 : 3.8, 475);
        }

        public void Breathe() { Play(BreathProperty, 0, 1.65, 1100); }

        private void Play(DependencyProperty property, double start, double end, int milliseconds, int delay = 0)
        {
            var motion=new DoubleAnimation(start, end, TimeSpan.FromMilliseconds(milliseconds))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay), AutoReverse = true, FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            if(property==EarProperty || property==BreathProperty)
                Timeline.SetDesiredFrameRate(motion,property==EarProperty ? 24 : 14);
            BeginAnimation(property,motion);
        }

        private Point lastPointer;
        private readonly System.Diagnostics.Stopwatch idleEye=System.Diagnostics.Stopwatch.StartNew();
        public void LookAt(Point point)
        {
            var direction = new Vector((point.X - ActualWidth / 2) / 120, (point.Y - 31) / 140);
            if (direction.Length > 1) direction.Normalize();
            if((lastPointer-point).Length>1){lastPointer=point;idleEye.Restart();}
            double t=idleEye.Elapsed.TotalSeconds;
            double rest=Math.Min(1,Math.Max(0,(t-.5)/1.8));
            double drift=Math.Max(0,Math.Min(1,(3.4-t)/1.6));
            rest=rest*rest*(3-2*rest);
            SetGaze(new Point(direction.X*2.1*(1-.45*rest)+.52*drift*rest*Math.Sin(1.7*t),
                direction.Y*1.2*(1-.45*rest)+.23*drift*rest*Math.Sin(2.4*t)));
        }

        public void LookAhead() { SetGaze(new Point()); }

        private void SetGaze(Point target)
        {
            if ((target - gazeTarget).LengthSquared < .0006) return;
            gazeTarget = target;
            MovePupil(TranslateTransform.XProperty, target.X*1.65);
            MovePupil(TranslateTransform.YProperty, target.Y*1.9);
        }

        private void MovePupil(DependencyProperty property, double target)
        {
            double start = (double)pupils.GetValue(property);
            pupils.SetValue(property, target);
            pupils.BeginAnimation(property, new DoubleAnimation(start, target, TimeSpan.FromMilliseconds(290))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
            }, HandoffBehavior.SnapshotAndReplace);
        }

        public void StopMotion()
        {
            foreach (DependencyProperty property in new[] { LidProperty, EarProperty, BreathProperty,Tilt,Flick,Tongue })
                BeginAnimation(property, null);
            pupils.BeginAnimation(TranslateTransform.XProperty,null);
            pupils.BeginAnimation(TranslateTransform.YProperty,null);
            pupils.X = pupils.Y = 0;
            gazeTarget = new Point();
        }
    }
}
