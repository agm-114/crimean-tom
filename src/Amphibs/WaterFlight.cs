namespace Amphibs;

internal enum WaterPhase { Flight, Approach, Runout, Afloat, Takeoff, Climb }

// Metres, metres per simulation second and height above the floating pose.
internal sealed class WaterFlight(float approachSpeed, float liftSpeed, float acceleration, float braking,
    float descent, float climb)
{
    internal WaterPhase Phase { get; private set; }
    internal float Speed { get; private set; }
    internal float Height { get; private set; }
    internal bool OnWater => Phase is WaterPhase.Afloat or WaterPhase.Runout or WaterPhase.Takeoff;
    internal const float HandoffHeight = 30;
    private float approachRemaining;

    private float ApproachTime(float speed, float height) => Math.Max(height / descent,
        speed > approachSpeed ? (speed - approachSpeed) / braking : (approachSpeed - speed) / acceleration);

    internal float LandingDistance(float speed, float height)
    {
        return Math.Max(speed, approachSpeed) * ApproachTime(speed, height) + approachSpeed * approachSpeed / (2 * braking);
    }

    // Reserve room for an abort just before liftoff, even with weak braking.
    internal float TakeoffDistance => liftSpeed * liftSpeed / (2 * acceleration) +
        Math.Max(liftSpeed * HandoffHeight / climb, liftSpeed * liftSpeed / (2 * braking));

    internal void Land(float speed, float height)
    {
        Speed = speed;
        Height = height;
        approachRemaining = ApproachTime(speed, height);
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
        if (Phase == WaterPhase.Approach) Phase = WaterPhase.Climb;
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
                Height = seconds >= approachRemaining ? 0 : Height * (1 - seconds / approachRemaining);
                approachRemaining -= seconds;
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
                if (Speed == liftSpeed) Phase = WaterPhase.Climb;
                break;
            case WaterPhase.Climb:
                if (Speed < liftSpeed) Speed = Math.Min(liftSpeed, Speed + acceleration * seconds);
                Height += climb * seconds;
                if (Height >= HandoffHeight && Speed >= liftSpeed) Phase = WaterPhase.Flight;
                break;
            default:
                return 0;
        }
        return (initial + Speed) * 0.5f * seconds;
    }
}
