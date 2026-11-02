namespace Rotation.Telemetry
{
    public static class RotationTelemetryEventCatalog
    {
        public static readonly RotationTelemetryEventDefinition SignupTransform =
            new RotationTelemetryEventDefinition(1, "user_start", 1001, "signup_transform");
        public static readonly RotationTelemetryEventDefinition NewbieGuideStep =
            new RotationTelemetryEventDefinition(2, "user_guide", 2001, "newbie_guide_step");
        public static readonly RotationTelemetryEventDefinition RoleCreateSuccess =
            new RotationTelemetryEventDefinition(3, "user_login", 3001, "role_create_success");
        public static readonly RotationTelemetryEventDefinition RoleLogin =
            new RotationTelemetryEventDefinition(3, "user_login", 3002, "role_login");
        public static readonly RotationTelemetryEventDefinition RoleLogout =
            new RotationTelemetryEventDefinition(3, "user_login", 3003, "role_logout");
        public static readonly RotationTelemetryEventDefinition ChallengeStart =
            new RotationTelemetryEventDefinition(4, "play", 4001, "challenge_start");
        public static readonly RotationTelemetryEventDefinition ChallengeEnd =
            new RotationTelemetryEventDefinition(4, "play", 4002, "challenge_end");
        public static readonly RotationTelemetryEventDefinition PveStart =
            new RotationTelemetryEventDefinition(4, "play", 4003, "pve_start");
        public static readonly RotationTelemetryEventDefinition PveEnd =
            new RotationTelemetryEventDefinition(4, "play", 4004, "pve_end");
        public static readonly RotationTelemetryEventDefinition UseItems =
            new RotationTelemetryEventDefinition(4, "play", 4005, "use_items");
        public static readonly RotationTelemetryEventDefinition AdvertisementPlay =
            new RotationTelemetryEventDefinition(5, "economy_log", 5001, "advertisement_play");
    }
}
