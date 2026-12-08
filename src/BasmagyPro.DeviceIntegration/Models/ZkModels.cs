namespace BasmagyPro.DeviceIntegration.Models;

public record ZkPunchRecord(
    int DeviceUserId,
    DateTime Timestamp,
    int VerifyMode,
    int PunchState,
    int WorkCode);

public record ZkUserRecord(
    int DeviceUserId,
    string Name,
    byte Privilege = 0, // 0 = User, 14 = Admin
    string Password = "",
    uint CardNumber = 0);
