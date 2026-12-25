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
            double num=0,den=0,depthNum=0,depthDen=0,speedNum=0,speedDen=0;
            double t0=Time(times[first]),d0=Distance(parts[0]);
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
                speedNum+=(t-t0)*(d-d0);
                speedDen+=(t-t0)*(t-t0);
            }
            double acceleration=num/den,depth=depthNum/depthDen,speed=speedNum/speedDen;
            double end=Time(times[first+parts.Count-1]);
            bool accelerating=1+acceleration*(2*end+1) is >=.15 and <=2.5;
            // Under constant depth velocity, inverse apparent size is linear.
            // Both the scale and the projected displacement must agree.
            bool perspective=Math.Abs(depth*t0)>=.08 && 1-depth*end>.5;
            // A speed change near the exit can leave the entry prediction
            // intact. Require a longer visible run to estimate its new slope.
            bool changed=parts.Count>=5 && speed is >=.35 and <=1.75 &&
                Close(parts[0],t0,Math.Clamp(Math.Max(Anchor.Width,Anchor.Height)*.2,2,6));
            for(int j=0;j<parts.Count;j++)
            {
                var b=parts[j];
                double t=Time(times[first+j]);
                bool stable=Size(b) is >=.8 and <=1.25;
                accelerating &= stable && Close(b,t+acceleration*t*(t+1),1.5);
                changed &= stable && Close(b,d0+speed*(t-t0),1.5);
                if(perspective)
                {
                    double scale=1/(1-depth*t);
                    perspective=Math.Abs(Size(b)/scale-1)<=.065 &&
                        Close(b,t*(1+depth)*scale,1.5);
                }
            }
            return accelerating || perspective || changed;
        }
    }
}
