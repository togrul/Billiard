namespace Kiy.Core
{
    public struct Ball
    {
        public FxVec2 Pos;
        public FxVec2 Vel;
        public Fx Wx, Wy, Wz;   // angular velocity; Z is up (side spin)
        public bool OnTable;
        public int Pocket;      // pocket index once dropped, otherwise -1
        public Fx Fall;         // seconds the centre has been over a pocket's hole (falling); 0 on the table

        public bool IsMoving
        {
            get { return OnTable && (Vel.X.Raw | Vel.Y.Raw | Wx.Raw | Wy.Raw | Wz.Raw | Fall.Raw) != 0; }
        }
    }

    /// <summary>Everything a player decides about one stroke. This is what travels to the server.</summary>
    public struct Shot
    {
        public int Angle;   // FxTrig units, 0 = +X, counter-clockwise
        public int Power;   // 1..1000
        public int SpinX;   // -1000..1000, positive = right side of the cue ball
        public int SpinY;   // -1000..1000, positive = above centre (follow), negative = draw
        public int Ball;    // the ball the cue strikes: always 0 (the cue ball) except in free pyramid, where any ball may be
        public int Call;    // 8-ball, shooting at the 8: 1 + the index of the called pocket; 0 = no call

        public Shot(int angle, int power, int spinX, int spinY, int ball = 0, int call = 0)
        {
            Angle = angle; Power = power; SpinX = spinX; SpinY = spinY; Ball = ball; Call = call;
        }
    }

    public enum SimEventType { BallBall, Cushion, Pocket }

    public struct SimEvent
    {
        public SimEventType Type;
        public int Step;
        public int A;        // ball
        public int B;        // other ball, or pocket index, or -1
        public Fx Speed;     // closing speed, for sound volume
    }
}
