namespace Amphibs;

internal enum WaterPhase { Flight, Approach, Runout, Afloat, Takeoff, Climb }

// Metres, metres per simulation second and height above the floating pose.
internal sealed class WaterFlight(float approachSpeed, float liftSpeed, float acceleration, float braking,
    float descent, float climb, float flareSeconds = 3, float rotationSeconds = 1.5f, float handoffHeight = 30)
{
    internal WaterPhase Phase { get; private set; }
    internal float Speed { get; private set; }
    internal float Height { get; private set; }
    internal float Planing => Math.Clamp(Speed / liftSpeed, 0, 1);
    internal float ClimbPitch => Math.Clamp(MathF.Atan2(climb, liftSpeed) * 180 / MathF.PI + 1.5f, 3, 15);
    internal bool OnWater => Phase is WaterPhase.Afloat or WaterPhase.Runout or WaterPhase.Takeoff;
    private float approachRemaining;
    private float sinkRate;
    private float flareTime;
    private float rotationRemaining;

    private float ApproachTime(float speed, float height) => Math.Max(height / descent + Math.Min(flareSeconds / 2, height / descent),
        speed > approachSpeed ? (speed - approachSpeed) / braking : (approachSpeed - speed) / acceleration);

    internal float LandingDistance(float speed, float height)
    {
        return Math.Max(speed, approachSpeed) * ApproachTime(speed, height) + approachSpeed * approachSpeed / (2 * braking);
    }

    // Reserve room for an abort just before liftoff, even with weak braking.
    internal float TakeoffDistance => liftSpeed * liftSpeed / (2 * acceleration) +
        Math.Max(liftSpeed * (handoffHeight / climb + rotationSeconds / 2), liftSpeed * liftSpeed / (2 * braking));

    internal void Land(float speed, float height)
    {
        Speed = speed;
        Height = height;
        approachRemaining = ApproachTime(speed, height);
        flareTime = Math.Min(flareSeconds, approachRemaining);
        sinkRate = height / (approachRemaining - flareTime * 0.5f);
        Phase = WaterPhase.Approach;
    }

    internal void Stop()
    {
        Speed = Height = 0;
        Phase = WaterPhase.Afloat;
    }

    internal void TakeOff()
    {
        if (Phase == WaterPhase.Afloat) Phase = WaterPhase.Takeoff;
    }

    internal void Abort()
    {
        if (Phase == WaterPhase.Approach)
        {
            rotationRemaining = 0;
            Phase = WaterPhase.Climb;
        }
        else if (Phase == WaterPhase.Takeoff) Phase = WaterPhase.Runout;
    }

    internal float Step(float seconds)
    {
        if (seconds <= 0) return 0;
        float initial = Speed;
        switch (Phase)
        {
            case WaterPhase.Approach:
                // Stretch the descent if the aircraft needs more time to reach touchdown speed.
                Speed += Math.Clamp(approachSpeed - Speed, -braking * seconds, acceleration * seconds);
                approachRemaining = Math.Max(0, approachRemaining - seconds);
                // Reduce sink rate linearly to zero during the flare.
                Height = sinkRate * (approachRemaining >= flareTime
                    ? approachRemaining - flareTime * 0.5f
                    : approachRemaining * approachRemaining / (2 * flareTime));
                if (Height == 0)
                {
                    Speed = approachSpeed;
                    Phase = WaterPhase.Runout;
                }
                break;
            case WaterPhase.Runout:
                Speed = Math.Max(0, Speed - braking * seconds);
                if (Speed == 0) Stop();
                break;
            case WaterPhase.Takeoff:
                Speed = Math.Min(liftSpeed, Speed + acceleration * seconds);
                if (Speed == liftSpeed)
                {
                    rotationRemaining = rotationSeconds;
                    Phase = WaterPhase.Climb;
                }
                break;
            case WaterPhase.Climb:
                if (Speed < liftSpeed) Speed = Math.Min(liftSpeed, Speed + acceleration * seconds);
                // Integrate a linear ramp from zero vertical speed to the configured climb rate.
                float remaining = Math.Max(0, rotationRemaining - seconds);
                float rampLoss = rotationRemaining > 0 ? (rotationRemaining - remaining) *
                    (rotationRemaining + remaining) / (2 * rotationSeconds) : 0;
                Height += climb * (seconds - rampLoss);
                rotationRemaining = remaining;
                if (Height >= handoffHeight && Speed >= liftSpeed) Phase = WaterPhase.Flight;
                break;
            default:
                return 0;
        }
        return (initial + Speed) * 0.5f * seconds;
    }
}
