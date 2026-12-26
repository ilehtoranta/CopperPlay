namespace CopperPlay;

public static partial class TrackContinuity
{
    // Use the two incoming intervals as one time unit. Project displacement
    // onto that direction, retaining the perpendicular residual as a veto.
    readonly record struct MotionFit(ObjectTrack Anchor,double Dx,double Dy,int Start,double Duration)
    {
        double Time(int field)=>(field-Start)/Duration;
        double Distance(ObjectTrack b)=>((b.X-Anchor.X)*Dx+(b.Y-Anchor.Y)*Dy)/(Dx*Dx+Dy*Dy);
        double Size(ObjectTrack b)=>Math.Sqrt((double)b.Width*b.Height/Anchor.Width/Anchor.Height);

        bool Close(ObjectTrack b,double distance,double tolerance)=>
            Math.Abs(b.X-Anchor.X-Dx*distance)<=tolerance &&
            Math.Abs(b.Y-Anchor.Y-Dy*distance)<=tolerance;

        public bool Plausible(ObjectTrack b,int field)
        {
            double t=Time(field),d=Distance(b);
            if(d<=0 || d<t*.5 || d>t*1.75 || !Close(b,d,2)) return false;
            double x=(double)b.Width/Anchor.Width,y=(double)b.Height/Anchor.Height;
            return b.Color==Anchor.Color && b.Shape!=0 && x is >=.6 and <=1.65 &&
                y is >=.6 and <=1.65 && x/y is >=.8 and <=1.25 &&
                b.Area/(Anchor.Area*x*y) is >=.8 and <=1.25 &&
                System.Numerics.BitOperations.PopCount((uint)(Anchor.Shape^b.Shape))<=3;
        }

        public bool Predicts(List<ObjectTrack> parts,int[] times,int first)
        {
            // Reserve the final sample for prediction. Fit the other points
            // by least squares with the last incoming position fixed.
            double num=0,den=0,depthNum=0,depthDen=0;
            double t0=Time(times[first]);
            for(int j=0;j<parts.Count-1;j++)
            {
                double t=Time(times[first+j]),d=Distance(parts[j]);
                // A quadratic through (-1,-1) and (0,0) preserves the measured
                // incoming displacement rather than its instantaneous speed.
                double basis=t*(t+1);
                num+=basis*(d-t);
                den+=basis*basis;
                depthNum+=t*(1-1/Size(parts[j]));
                depthDen+=t*t;
            }
            double acceleration=num/den,depth=depthNum/depthDen;
            double end=Time(times[first+parts.Count-1]);
            bool accelerating=1+acceleration*(2*end+1) is >=.15 and <=2.5;
            // Under constant depth velocity, inverse apparent size is linear.
            // Both the scale and the projected displacement must agree.
            bool perspective=Math.Abs(depth*t0)>=.08 && 1-depth*end>.5;
            for(int j=0;j<parts.Count;j++)
            {
                var b=parts[j];
                double t=Time(times[first+j]);
                bool stable=Size(b) is >=.8 and <=1.25;
                accelerating &= stable && Close(b,t+acceleration*t*(t+1),1.5);
                if(perspective)
                {
                    double scale=1/(1-depth*t);
                    perspective=Math.Abs(Size(b)/scale-1)<=.065 &&
                        Close(b,t*(1+depth)*scale,1.5);
                }
            }
            return accelerating || perspective;
        }

        // If the object changed speed while hidden, its new velocity can
        // persist for only part of the return. Estimate intercept and slope
        // from four observations, then require two successful predictions.
        // Never fit past a failed prediction or extend through that point.
        public int ExitLength(List<ObjectTrack> parts,int[] times,int first)
        {
            if(parts.Count<6 || !Close(parts[0],Time(times[first]),
                Math.Clamp(Math.Max(Anchor.Width,Anchor.Height)*.2,2,6))) return 0;
            double sum=0,square=0,position=0,cross=0;
            for(int j=0;j<4;j++)
            {
                double t=Time(times[first+j]),d=Distance(parts[j]);
                sum+=t;square+=t*t;position+=d;cross+=t*d;
            }
            double speed=(4*cross-sum*position)/(4*square-sum*sum);
            if(speed is <.35 or >1.75) return 0;
            double intercept=(position-speed*sum)/4;
            int n=0;
            for(;n<parts.Count;n++)
            {
                var b=parts[n];
                if(Size(b) is <.8 or >1.25 ||
                   !Close(b,intercept+speed*Time(times[first+n]),1.5)) break;
            }
            return n>=6 ? n : 0;
        }
    }
}
