using BasmagyPro.Application.Services;
using BasmagyPro.DeviceIntegration.Exporters;
using BasmagyPro.DeviceIntegration.Models;
using BasmagyPro.DeviceIntegration.Parsers;
using BasmagyPro.Domain.Entities;
using BasmagyPro.Domain.Enums;
using Xunit;

namespace BasmagyPro.UnitTests;

public class BasmagyProTests
{
    [Fact]
    public void ZkAttLogParser_ShouldParseRealSampleLines()
    {
        var sample = "7\t2026-12-01 12:21:27\t1\t255\t1\t0\n2\t2026-12-03 00:15:49\t1\t255\t1\t0";
        var parser = new ZkAttLogParser();

        var (records, invalid) = parser.ParseContent(sample);

        Assert.Equal(0, invalid);
        Assert.Equal(2, records.Count);
        Assert.Equal(7, records[0].DeviceUserId);
        Assert.Equal(255, records[0].PunchState);
    }

    [Fact]
    public void ZkUserDatExporter_ShouldRoundTrip72ByteRecords()
    {
        var exporter = new ZkUserDatExporter();
        var users = new[] { new ZkUserRecord(8, "ayman"), new ZkUserRecord(9, "kareem") };

        var bytes = exporter.BuildUserDatBytes(users);
        Assert.Equal(144, bytes.Length);
        Assert.Equal(30008, BitConverter.ToUInt16(bytes, 0));
        Assert.Equal(0, bytes[39]);

        var parsed = exporter.ParseUserDatBytes(bytes);
        Assert.Equal(2, parsed.Count);
        Assert.Equal("ayman", parsed[0].Name);
        Assert.Equal(9, parsed[1].DeviceUserId);
    }

    [Fact]
    public void AttendanceEngine_ShouldAssignMidnightPunchToPreviousWorkDay()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift { StartTime = new(12, 0, 0), EndTime = new(22, 0, 0), DayCutoffTime = new(6, 0, 0) };
        var emp = new Employee { Id = 1, DeviceUserId = 2 };
        var policy = new PayrollPolicy();

        var punches = new[]
        {
            new RawPunchLog { DeviceUserId = 2, Timestamp = new DateTime(2026, 12, 2, 11, 59, 20) },
            new RawPunchLog { DeviceUserId = 2, Timestamp = new DateTime(2026, 12, 3, 0, 15, 49) }
        };

        var result = engine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(),
            new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 2));

        Assert.Single(result);
        Assert.Equal(AttendanceStatus.Present, result[0].Status);
        Assert.Equal(new DateTime(2026, 12, 3, 0, 15, 49), result[0].CheckOut);
    }

    [Fact]
    public void AttendanceEngine_ShouldMarkOfficialHolidayWithoutAbsence()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift();
        var emp = new Employee { Id = 1, DeviceUserId = 1 };
        var policy = new PayrollPolicy();
        var holidays = new[] { new OfficialHoliday { Date = new DateOnly(2026, 12, 5), Name = "عيد رسمي" } };

        var result = engine.CalculateRange(emp, shift, policy, Array.Empty<RawPunchLog>(), Array.Empty<LeaveRecord>(),
            new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 5), holidays);

        Assert.Single(result);
        Assert.Equal(AttendanceStatus.Holiday, result[0].Status);
    }

    [Fact]
    public void AttendanceEngine_ShouldClampEarlyCheckInToShiftStart()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift
        {
            StartTime = new(9, 0, 0),
            EndTime = new(17, 0, 0),
            DayCutoffTime = new(6, 0, 0),
            RequiredDailyHours = 8.0
        };
        var emp = new Employee { Id = 1, DeviceUserId = 1 };
        var policy = new PayrollPolicy();

        var punches = new[]
        {
            new RawPunchLog { DeviceUserId = 1, Timestamp = new DateTime(2026, 12, 6, 8, 25, 0) },
            new RawPunchLog { DeviceUserId = 1, Timestamp = new DateTime(2026, 12, 6, 17, 0, 0) }
        };

        var result = engine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(),
            new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6));

        Assert.Single(result);
        Assert.Equal(new DateTime(2026, 12, 6, 8, 25, 0), result[0].CheckIn);
        Assert.Equal(480, result[0].WorkedMinutes);
        Assert.Equal(0, result[0].LateMinutes);
        Assert.Equal(0, result[0].OvertimeMinutes);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateFixedWithDeductionsAndAdjustments()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 10.0 };
        var emp = new Employee
        {
            Id = 1,
            DeviceUserId = 1,
            BaseSalary = 2600m
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.PerActualMinute,
            AbsentPenaltyDays = 1.0,
            MissingPunchPenaltyDays = 0.5,
            OvertimeMultiplier = 1.5
        };

        var records = new[]
        {
            new DailyAttendance { EmployeeId = 1, Status = AttendanceStatus.Present, LateMinutes = 60, OvertimeMinutes = 60 },
            new DailyAttendance { EmployeeId = 1, Status = AttendanceStatus.Absent },
            new DailyAttendance { EmployeeId = 1, Status = AttendanceStatus.MissingPunch }
        };

        var adjustments = new[]
        {
            new SalaryAdjustment { EmployeeId = 1, Type = AdjustmentType.Bonus, Amount = 200m },
            new SalaryAdjustment { EmployeeId = 1, Type = AdjustmentType.Advance, Amount = 100m }
        };

        // daily=100, hourly=10, overtime=10*1.5=15 -> 20 (rounded to nearest 10), absent=100, missing=50, late=10, advance=100 -> deductions=260, bonus=200
        // net = 2600 + 20 + 200 - 260 = 2560
        var summary = engine.CalculatePayroll(emp, shift, policy, records, adjustments);

        Assert.Equal(20m, summary.OvertimeAmount);
        Assert.Equal(200m, summary.BonusAmount);
        Assert.Equal(260m, summary.TotalDeductions);
        Assert.Equal(2560m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateActualWorkedHours()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 };
        var emp = new Employee
        {
            Id = 2,
            DeviceUserId = 2,
            BaseSalary = 2400m
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily=80, hourly=10
            CalculationMethod = SalaryCalculationMethod.ActualWorkedHours
        };
        var records = new[]
        {
            new DailyAttendance { EmployeeId = 2, Status = AttendanceStatus.Present, WorkedMinutes = 600 } // 10 hours -> 100
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records);
        Assert.Equal(100m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateDynamicLateSlabs()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 };
        var emp = new Employee
        {
            Id = 3,
            DeviceUserId = 3,
            BaseSalary = 3000m
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily = 100
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.BySlabs,
            LateSlabsJson = "[{\"MaxMinutes\":15,\"PenaltyDays\":0.1},{\"MaxMinutes\":45,\"PenaltyDays\":0.25},{\"MaxMinutes\":90,\"PenaltyDays\":0.75}]"
        };
        var records = new[]
        {
            new DailyAttendance { EmployeeId = 3, Status = AttendanceStatus.Present, LateMinutes = 10 },  // 10
            new DailyAttendance { EmployeeId = 3, Status = AttendanceStatus.Present, LateMinutes = 30 },  // 25
            new DailyAttendance { EmployeeId = 3, Status = AttendanceStatus.Present, LateMinutes = 60 },  // 75
            new DailyAttendance { EmployeeId = 3, Status = AttendanceStatus.Present, LateMinutes = 120 }  // 100 (exceeded all slabs)
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records);
        Assert.Equal(210m, summary.TotalDeductions);
        Assert.Equal(2790m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateMinuteBasedLateSlabs()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 }; // 480 mins/day
        var emp = new Employee
        {
            Id = 4,
            DeviceUserId = 4,
            BaseSalary = 2400m
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily = 80, hourly = 10, minute = 10/60
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.BySlabs,
            LateSlabsJson = "[{\"MaxMinutes\":30,\"PenaltyMinutes\":60},{\"MaxMinutes\":60,\"PenaltyMinutes\":120}]"
        };
        var records = new[]
        {
            new DailyAttendance { EmployeeId = 4, Status = AttendanceStatus.Present, LateMinutes = 20 }, // 60 mins = 10m
            new DailyAttendance { EmployeeId = 4, Status = AttendanceStatus.Present, LateMinutes = 45 }, // 120 mins = 20m
            new DailyAttendance { EmployeeId = 4, Status = AttendanceStatus.Present, LateMinutes = 90 }  // exceeded = 80m (dailyRate)
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records);
        Assert.Equal(110m, summary.TotalDeductions);
        Assert.Equal(2290m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateMixedUnitsAndEarlyLeaveSlabs()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 }; // 480 mins/day
        var emp = new Employee
        {
            Id = 5,
            DeviceUserId = 5,
            BaseSalary = 2400m
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily = 80, hourly = 10, minute = 10/60
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.BySlabs,
            LateSlabsJson = "[{\"MaxMinutes\":30,\"PenaltyUnit\":1,\"PenaltyValue\":60},{\"MaxMinutes\":60,\"PenaltyUnit\":2,\"PenaltyValue\":2},{\"MaxMinutes\":90,\"PenaltyUnit\":3,\"PenaltyValue\":0.5}]",
            EarlyLeaveDeductionMode = DeductionMode.BySlabs,
            EarlyLeaveSlabsJson = "[{\"MaxMinutes\":60,\"PenaltyUnit\":1,\"PenaltyValue\":60},{\"MaxMinutes\":120,\"PenaltyUnit\":2,\"PenaltyValue\":2}]"
        };
        var records = new[]
        {
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, LateMinutes = 20 },       // 60m = 10
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, LateMinutes = 45 },       // 2h = 20
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, LateMinutes = 80 },       // 0.5d = 40
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, EarlyLeaveMinutes = 50 }, // 60m = 10
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, EarlyLeaveMinutes = 100 } // 2h = 20
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records);
        Assert.Equal(100m, summary.TotalDeductions);
        Assert.Equal(2300m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldCalculateInstallmentAdvances()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 };
        var emp = new Employee { Id = 6, DeviceUserId = 6, BaseSalary = 6000m };
        var policy = new PayrollPolicy { WorkingDaysPerPeriod = 30, CalculationMethod = SalaryCalculationMethod.FixedWithDeductions };

        var loan = new SalaryAdjustment
        {
            EmployeeId = 6,
            Type = AdjustmentType.Advance,
            Amount = 5000m,
            RepaymentMode = AdvanceRepaymentMode.Installments,
            InstallmentPeriod = SalaryPeriod.Monthly,
            InstallmentsCount = 5,
            PaidAmount = 0m
        };

        var summary1 = engine.CalculatePayroll(emp, shift, policy, Array.Empty<DailyAttendance>(), new[] { loan });
        Assert.Equal(1000m, summary1.AdvancesAmount);
        Assert.Equal(5000m, summary1.NetSalary);

        loan.PaidAmount = 5000m;
        loan.IsSettled = true;
        var summarySettled = engine.CalculatePayroll(emp, shift, policy, Array.Empty<DailyAttendance>(), new[] { loan });
        Assert.Equal(0m, summarySettled.AdvancesAmount);
        Assert.Equal(6000m, summarySettled.NetSalary);
    }

    [Fact]
    public void AttendanceAndPayroll_ShouldHandleMultipleLeavesOnSameDay_AndUnpaidLeaveDeduction()
    {
        var attEngine = new AttendanceEngine();
        var payEngine = new PayrollEngine();

        var shift = new Shift
        {
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(17, 0, 0),
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 8.0,
            GracePeriodMinutes = 0,
            WeeklyOffDay = DayOfWeek.Friday
        };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily = 100
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.PerActualMinute
        };
        var emp = new Employee { Id = 4, DeviceUserId = 4, BaseSalary = 3000m };

        var d1 = new DateOnly(2026, 12, 6);
        var d2 = new DateOnly(2026, 12, 7);

        var punches = new[]
        {
            new RawPunchLog { DeviceUserId = 4, Timestamp = new DateTime(2026, 12, 6, 10, 0, 0) }, // 60 mins late
            new RawPunchLog { DeviceUserId = 4, Timestamp = new DateTime(2026, 12, 6, 17, 0, 0) }
        };
        var leaves = new[]
        {
            new LeaveRecord { EmployeeId = 4, Date = d1, Type = LeaveType.Permission, PermissionMinutes = 30 },
            new LeaveRecord { EmployeeId = 4, Date = d1, Type = LeaveType.Permission, PermissionMinutes = 30 }, // total 60 mins perm -> 0 late
            new LeaveRecord { EmployeeId = 4, Date = d2, Type = LeaveType.Unpaid } // unpaid leave -> deduct 1 day (100)
        };

        var daily = attEngine.CalculateRange(emp, shift, policy, punches, leaves, d1, d2);
        Assert.Equal(0, daily[0].LateMinutes);
        Assert.Equal(AttendanceStatus.Leave, daily[1].Status);

        var summary = payEngine.CalculatePayroll(emp, shift, policy, daily, null, leaves);
        Assert.Equal(1, summary.LeaveDays);
        Assert.Equal(100m, summary.TotalDeductions);
        Assert.Equal(2900m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ShouldDeductEarlyLeaveMinutes_InFixedWithDeductions()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 };
        var emp = new Employee { Id = 5, DeviceUserId = 5, BaseSalary = 2400m };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily=80, hourly=10
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            LateDeductionMode = DeductionMode.PerActualMinute
        };

        var records = new[]
        {
            new DailyAttendance { EmployeeId = 5, Status = AttendanceStatus.Present, EarlyLeaveMinutes = 120 } // 2 hours = 20
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records);
        Assert.Equal(120, summary.TotalEarlyLeaveMinutes);
        Assert.Equal(20m, summary.TotalDeductions);
        Assert.Equal(2380m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_ActualWorkedMinutes_ShouldIncludeOvertimePremiumAndPaidOffDays()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 8.0 };
        var emp = new Employee { Id = 6, DeviceUserId = 6, BaseSalary = 2400m };
        var policy = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 30, // daily=80, hourly=10
            CalculationMethod = SalaryCalculationMethod.ActualWorkedMinutes,
            OvertimeMultiplier = 1.5
        };

        var d1 = new DateOnly(2026, 12, 1);
        var d2 = new DateOnly(2026, 12, 2);
        var d3 = new DateOnly(2026, 12, 3);

        var records = new[]
        {
            // 10 ساعات عمل منها ساعتين إضافي: 10*10 = 100 + علاوة 0.5*20 = 10 -> 110
            new DailyAttendance { EmployeeId = 6, WorkDate = d1, Status = AttendanceStatus.Present, WorkedMinutes = 600, OvertimeMinutes = 120 },
            // إجازة سنوية مدفوعة -> 80
            new DailyAttendance { EmployeeId = 6, WorkDate = d2, Status = AttendanceStatus.Leave },
            // عطلة رسمية بدون حضور -> 80
            new DailyAttendance { EmployeeId = 6, WorkDate = d3, Status = AttendanceStatus.Holiday }
        };
        var leaves = new[]
        {
            new LeaveRecord { EmployeeId = 6, Date = d2, Type = LeaveType.Annual }
        };

        var summary = engine.CalculatePayroll(emp, shift, policy, records, null, leaves);
        Assert.Equal(10m, summary.OvertimeAmount);
        Assert.Equal(270m, summary.NetSalary);
    }

    [Fact]
    public void AttendanceEngine_ShouldApplyPermissionToEarlyLeave_AndPreventOvertimeGaming()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift
        {
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(17, 0, 0),
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 8.0,
            GracePeriodMinutes = 0
        };
        var policy = new PayrollPolicy { OvertimeMinThresholdMinutes = 30 };
        var emp = new Employee { Id = 7, DeviceUserId = 7 };

        var d1 = new DateOnly(2026, 12, 8);
        var d2 = new DateOnly(2026, 12, 9);

        var punches = new[]
        {
            // اليوم 1: حضور في الموعد وانصراف مبكر 45 دقيقة مع إذن 60 دقيقة -> 0 انصراف مبكر
            new RawPunchLog { DeviceUserId = 7, Timestamp = new DateTime(2026, 12, 8, 9, 0, 0) },
            new RawPunchLog { DeviceUserId = 7, Timestamp = new DateTime(2026, 12, 8, 16, 15, 0) },
            // اليوم 2: حضور متأخر ساعتين وبقاء ساعة بعد نهاية الوردية (إجمالي 7 ساعات < 8) -> لا يحصل على إضافي
            new RawPunchLog { DeviceUserId = 7, Timestamp = new DateTime(2026, 12, 9, 11, 0, 0) },
            new RawPunchLog { DeviceUserId = 7, Timestamp = new DateTime(2026, 12, 9, 18, 0, 0) }
        };
        var leaves = new[]
        {
            new LeaveRecord { EmployeeId = 7, Date = d1, Type = LeaveType.Permission, PermissionMinutes = 60 }
        };

        var daily = engine.CalculateRange(emp, shift, policy, punches, leaves, d1, d2);
        Assert.Equal(0, daily[0].EarlyLeaveMinutes);
        Assert.Equal(120, daily[1].LateMinutes);
        Assert.Equal(0, daily[1].OvertimeMinutes);
    }

    [Fact]
    public void AttendanceEngine_ShouldSupportAfterMidnightShiftAndHolidayWork()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift
        {
            StartTime = new TimeSpan(0, 30, 0),
            EndTime = new TimeSpan(5, 30, 0),
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 5.0,
            GracePeriodMinutes = 10
        };
        var policy = new PayrollPolicy { OvertimeMinThresholdMinutes = 30 };
        var emp = new Employee { Id = 8, DeviceUserId = 8 };

        var d1 = new DateOnly(2026, 12, 10);
        var d2 = new DateOnly(2026, 12, 11);

        var punches = new[]
        {
            // وردية تبدأ 00:30 فجراً (تُنسب ليوم العمل 2026-12-10 بسبب cutoff 06:00)
            new RawPunchLog { DeviceUserId = 8, Timestamp = new DateTime(2026, 12, 11, 0, 35, 0) },
            new RawPunchLog { DeviceUserId = 8, Timestamp = new DateTime(2026, 12, 11, 5, 30, 0) },
            // حضور فعلي في يوم عطلة رسمية (2026-12-11)
            new RawPunchLog { DeviceUserId = 8, Timestamp = new DateTime(2026, 12, 12, 1, 0, 0) },
            new RawPunchLog { DeviceUserId = 8, Timestamp = new DateTime(2026, 12, 12, 4, 0, 0) }
        };
        var holidays = new[] { new OfficialHoliday { Date = d2, Name = "عطلة رسمية" } };

        var daily = engine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(), d1, d2, holidays);
        Assert.Equal(AttendanceStatus.Present, daily[0].Status);
        Assert.Equal(0, daily[0].LateMinutes); // 5 دقائق ضمن فترة السماح 10
        Assert.Equal(AttendanceStatus.Holiday, daily[1].Status);
        Assert.Equal(180, daily[1].WorkedMinutes);
        Assert.Equal(180, daily[1].OvertimeMinutes);
    }

    [Fact]
    public void Shift_CrossesMidnight_ShouldOnlyBeTrueWhenEndBeforeStart()
    {
        var lateEvening = new Shift { StartTime = new TimeSpan(14, 0, 0), EndTime = new TimeSpan(23, 0, 0) };
        var overnight = new Shift { StartTime = new TimeSpan(22, 0, 0), EndTime = new TimeSpan(4, 0, 0) };

        Assert.False(lateEvening.CrossesMidnight);
        Assert.True(overnight.CrossesMidnight);
    }

    [Fact]
    public void AttendanceEngine_EarlyCheckIn_ShouldNeverCountAsOvertime_AndOnlyCountAfterOfficialShiftEnd()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift
        {
            StartTime = new TimeSpan(12, 0, 0),
            EndTime = new TimeSpan(23, 30, 0),
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 11.5,
            GracePeriodMinutes = 15
        };
        var policy = new PayrollPolicy { OvertimeMinThresholdMinutes = 30 };
        var emp = new Employee { Id = 9, DeviceUserId = 9 };

        var d1 = new DateOnly(2026, 12, 5);
        var d2 = new DateOnly(2026, 12, 6);

        var punches = new[]
        {
            // حضور مبكر جداً (قبل الموعد بساعتين) وانصراف في الموعد -> ساعات العمل = 11.5 س فقط، والإضافي = 0
            new RawPunchLog { DeviceUserId = 9, Timestamp = new DateTime(2026, 12, 5, 10, 0, 0) },
            new RawPunchLog { DeviceUserId = 9, Timestamp = new DateTime(2026, 12, 5, 23, 30, 0) },
            // حضور مبكر بساعة وبقاء 45 دقيقة بعد نهاية الوردية الرسمية -> الإضافي = 45 دقيقة فقط (بعد 23:30)
            new RawPunchLog { DeviceUserId = 9, Timestamp = new DateTime(2026, 12, 6, 11, 0, 0) },
            new RawPunchLog { DeviceUserId = 9, Timestamp = new DateTime(2026, 12, 7, 0, 15, 40) }
        };

        var daily = engine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(), d1, d2);
        Assert.Equal(690, daily[0].WorkedMinutes);
        Assert.Equal(0, daily[0].OvertimeMinutes);

        Assert.Equal(735, daily[1].WorkedMinutes);
        Assert.Equal(45, daily[1].OvertimeMinutes);
    }

    [Fact]
    public void AttendanceEngine_MinuteTruncation_ShouldKeepEarlyLeaveExactOnMinuteBoundary()
    {
        var engine = new AttendanceEngine();
        var shift = new Shift
        {
            StartTime = new TimeSpan(12, 0, 0),
            EndTime = new TimeSpan(23, 30, 0),
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 11.5,
            GracePeriodMinutes = 15
        };
        var policy = new PayrollPolicy { OvertimeMinThresholdMinutes = 30 };
        var emp = new Employee { Id = 10, DeviceUserId = 10 };
        var d1 = new DateOnly(2026, 12, 6);

        var punches = new[]
        {
            new RawPunchLog { DeviceUserId = 10, Timestamp = new DateTime(2026, 12, 6, 11, 58, 34) },
            new RawPunchLog { DeviceUserId = 10, Timestamp = new DateTime(2026, 12, 6, 22, 30, 12) }
        };

        var daily = engine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(), d1, d1);
        Assert.Equal(60, daily[0].EarlyLeaveMinutes); // 22:30 vs 23:30 = 60m exact (not truncated to 59m)
        Assert.Equal(0, daily[0].LateMinutes);
    }

    [Fact]
    public void SalaryAdjustment_GetScheduledAdvanceDeduction_ShouldReturnExactRemainingWithoutOverDeductingOrStalling()
    {
        var smallRemaining = new SalaryAdjustment
        {
            EmployeeId = 1,
            Type = AdjustmentType.Advance,
            Amount = 104m,
            PaidAmount = 100m,
            RepaymentMode = AdvanceRepaymentMode.FullNextPayroll,
            InstallmentsCount = 1
        };

        var oddRemaining = new SalaryAdjustment
        {
            EmployeeId = 1,
            Type = AdjustmentType.Advance,
            Amount = 115m,
            PaidAmount = 100m,
            RepaymentMode = AdvanceRepaymentMode.Installments,
            InstallmentsCount = 3
        };

        Assert.Equal(4m, smallRemaining.GetScheduledAdvanceDeduction());
        Assert.Equal(15m, oddRemaining.GetScheduledAdvanceDeduction());
    }

    [Fact]
    public void EarlyLeaveGracePeriod_ShouldWaiveWithinGraceAndDeductFullMinutesWhenExceeded()
    {
        var attEngine = new AttendanceEngine();
        var payEngine = new PayrollEngine();

        var shift = new Shift
        {
            StartTime = new TimeSpan(13, 0, 0),
            EndTime = new TimeSpan(23, 0, 0), // 11 مساءً
            DayCutoffTime = new TimeSpan(6, 0, 0),
            RequiredDailyHours = 10.0,
            GracePeriodMinutes = 15,
            EarlyLeaveGracePeriodMinutes = 60,
            WeeklyOffDay = DayOfWeek.Friday
        };

        var policy = new PayrollPolicy
        {
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            WorkingDaysPerPeriod = 26,
            EarlyLeaveDeductionMode = DeductionMode.BySlabs,
            EarlyLeaveSlabsJson = System.Text.Json.JsonSerializer.Serialize(new List<LateSlabRule>
            {
                new() { MaxMinutes = 61, PenaltyUnit = SlabPenaltyUnit.Hours, PenaltyValue = 1 }
            })
        };

        var emp = new Employee { Id = 11, DeviceUserId = 11, BaseSalary = 2600m }; // 100/day = 10/hour
        var d1 = new DateOnly(2026, 12, 7); // داخل فترة السماح (10:01 -> 59 دقيقة)
        var d2 = new DateOnly(2026, 12, 8); // متجاوز لفترة السماح (09:59 -> 61 دقيقة)

        var punches = new[]
        {
            new RawPunchLog { DeviceUserId = 11, Timestamp = new DateTime(2026, 12, 7, 13, 0, 0) },
            new RawPunchLog { DeviceUserId = 11, Timestamp = new DateTime(2026, 12, 7, 22, 1, 0) },
            new RawPunchLog { DeviceUserId = 11, Timestamp = new DateTime(2026, 12, 8, 13, 0, 0) },
            new RawPunchLog { DeviceUserId = 11, Timestamp = new DateTime(2026, 12, 8, 21, 59, 0) }
        };

        var daily = attEngine.CalculateRange(emp, shift, policy, punches, Array.Empty<LeaveRecord>(), d1, d2);
        Assert.Equal(0, daily[0].EarlyLeaveMinutes);
        Assert.Equal(61, daily[1].EarlyLeaveMinutes);

        var summary = payEngine.CalculatePayroll(emp, shift, policy, daily);
        Assert.Equal(10m, summary.TotalDeductions); // خصم ساعة واحدة (10 جنيه) عن يوم 8 فقط
        Assert.Equal(2590m, summary.NetSalary);
    }

    [Fact]
    public void PayrollEngine_OvertimeUnitHours_ShouldApplyMultiplierAccurately()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 10.0 };
        var emp = new Employee { Id = 20, DeviceUserId = 20, BaseSalary = 2600m }; // daily=100, hourly=10
        var records = new[]
        {
            new DailyAttendance { EmployeeId = 20, Status = AttendanceStatus.Present, OvertimeMinutes = 120 } // 2 hours
        };

        // 1 ساعة = الساعة بساعة -> 2 * 10 * 1.0 = 20
        var policy1x = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            OvertimeUnit = OvertimeUnit.Hours,
            OvertimeMultiplier = 1.0
        };
        Assert.Equal(20m, engine.CalculatePayroll(emp, shift, policy1x, records).OvertimeAmount);

        // 1.5 ساعة = الساعة بساعة ونصف -> 2 * 10 * 1.5 = 30
        var policy15x = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            OvertimeUnit = OvertimeUnit.Hours,
            OvertimeMultiplier = 1.5
        };
        Assert.Equal(30m, engine.CalculatePayroll(emp, shift, policy15x, records).OvertimeAmount);

        // 0.5 ساعة = الساعة بنصف ساعة -> 2 * 10 * 0.5 = 10
        var policyHalf = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            OvertimeUnit = OvertimeUnit.Hours,
            OvertimeMultiplier = 0.5
        };
        Assert.Equal(10m, engine.CalculatePayroll(emp, shift, policyHalf, records).OvertimeAmount);
    }

    [Fact]
    public void PayrollEngine_OvertimeUnitMinutes_ShouldCalculateMinuteForMinuteAutomatically()
    {
        var engine = new PayrollEngine();
        var shift = new Shift { RequiredDailyHours = 10.0 };
        var emp = new Employee { Id = 21, DeviceUserId = 21, BaseSalary = 2600m }; // daily=100, hourly=10, minute=10/60

        // FixedWithDeductions: حتى لو كان OvertimeMultiplier مخزناً بقيمة 2.0، اختيار دقيقة يفرض 1:1 تلقائياً
        var policyFixed = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.FixedWithDeductions,
            OvertimeUnit = OvertimeUnit.Minutes,
            OvertimeMultiplier = 2.0
        };
        var recordsFixed = new[]
        {
            new DailyAttendance { EmployeeId = 21, Status = AttendanceStatus.Present, OvertimeMinutes = 120 } // 120m * (10/60) * 1 = 20
        };
        var fixedSummary = engine.CalculatePayroll(emp, shift, policyFixed, recordsFixed);
        Assert.Equal(20m, fixedSummary.OvertimeAmount);
        Assert.Equal(2620m, fixedSummary.NetSalary);

        // ActualWorkedMinutes: الدقائق الإضافية مشمولة بالفعل بنسبة 1:1 داخل WorkedMinutes فلا يُضاف فرق معامل
        var policyActual = new PayrollPolicy
        {
            WorkingDaysPerPeriod = 26,
            CalculationMethod = SalaryCalculationMethod.ActualWorkedMinutes,
            OvertimeUnit = OvertimeUnit.Minutes,
            OvertimeMultiplier = 2.0
        };
        var recordsActual = new[]
        {
            new DailyAttendance { EmployeeId = 21, Status = AttendanceStatus.Present, WorkedMinutes = 720, OvertimeMinutes = 120 } // 12h * 10 = 120
        };
        var actualSummary = engine.CalculatePayroll(emp, shift, policyActual, recordsActual);
        Assert.Equal(0m, actualSummary.OvertimeAmount);
        Assert.Equal(120m, actualSummary.NetSalary);
    }
}
