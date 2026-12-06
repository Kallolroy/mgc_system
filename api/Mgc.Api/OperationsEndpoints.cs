using System.Security.Claims;
using Mgc.Api.Data;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class OperationsEndpoints
{
    public static void MapOperationsEndpoints(this WebApplication app)
    {
        var staff = app.MapGroup("/api").RequireAuthorization("Staff");

        staff.MapGet("/inventory/items", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT i.InventoryItemId AS id, i.ItemName AS itemName, i.ItemIdentifier AS itemIdentifier,
                    i.ItemType AS itemType, i.UnitOfMeasure AS unitOfMeasure, i.Location AS location,
                    i.ConditionName AS conditionName, i.AcquiredDate AS acquiredDate,
                    i.AcquisitionCost AS acquisitionCost, i.IsActive AS isActive,
                    stock.CurrentQuantity AS currentQuantity
                FROM dbo.InventoryItems AS i
                INNER JOIN dbo.vw_InventoryCurrentStock AS stock
                    ON stock.InventoryItemId=i.InventoryItemId
                ORDER BY i.ItemName;
                """, ct))
            .WithName("ListInventoryItems")
            .WithSummary("List association inventory and current quantities.");

        staff.MapPost("/inventory/items", async Task<IResult> (
            InventoryItemRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.InventoryItems
                    (ItemName, ItemIdentifier, ItemType, UnitOfMeasure, Location,
                     ConditionName, AcquiredDate, AcquisitionCost, IsActive)
                OUTPUT INSERTED.InventoryItemId
                VALUES (@Name, @Identifier, @Type, @Unit, @Location,
                    @Condition, @AcquiredDate, @Cost, @IsActive);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.Text("@Name", request.ItemName.Trim(), 200),
                SqlDataAccess.Text("@Identifier", request.ItemIdentifier, 100),
                SqlDataAccess.P("@Type", request.ItemType),
                SqlDataAccess.Text("@Unit", request.UnitOfMeasure.Trim(), 30),
                SqlDataAccess.Text("@Location", request.Location, 200),
                SqlDataAccess.Text("@Condition", request.ConditionName, 50),
                SqlDataAccess.P("@AcquiredDate", request.AcquiredDate?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Cost", request.AcquisitionCost),
                SqlDataAccess.P("@IsActive", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            if (request.OpeningQuantity > 0)
            {
                await CoreEndpoints.ExecuteAsync(connection, transaction, """
                    INSERT INTO dbo.InventoryMovements
                        (InventoryItemId, MovementDate, MovementType, Quantity, ResponsiblePerson,
                         ToLocation, Remarks, RecordedByUserId)
                    VALUES (@ItemId, @Date, 'OPENING', @Quantity, @Person, @Location, @Remarks, @UserId);
                    """, ct,
                    SqlDataAccess.P("@ItemId", id),
                    SqlDataAccess.P("@Date", (request.AcquiredDate ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToDateTime(TimeOnly.MinValue)),
                    SqlDataAccess.Decimal("@Quantity", request.OpeningQuantity, 19, 3),
                    SqlDataAccess.Text("@Person", CoreEndpoints.UserId(user).ToString(), 200),
                    SqlDataAccess.Text("@Location", request.Location, 200),
                    SqlDataAccess.Text("@Remarks", "Initial registered quantity", 1000),
                    SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user)));
            }

            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "InventoryItems", id.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/inventory/items/{id}", new { id });
        })
        .WithName("CreateInventoryItem")
        .WithSummary("Register an association-owned item and its opening stock.");

        staff.MapPut("/inventory/items/{id:int}", async Task<IResult> (
            int id,
            InventoryItemRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await CoreEndpoints.FindAsync(db, """
                SELECT InventoryItemId AS id, ItemName AS itemName, ItemIdentifier AS itemIdentifier,
                    ItemType AS itemType, UnitOfMeasure AS unitOfMeasure, Location AS location,
                    ConditionName AS conditionName, IsActive AS isActive
                FROM dbo.InventoryItems WHERE InventoryItemId=@Id;
                """, ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.InventoryItems SET ItemName=@Name, ItemIdentifier=@Identifier,
                    ItemType=@Type, UnitOfMeasure=@Unit, Location=@Location, ConditionName=@Condition,
                    AcquiredDate=@AcquiredDate, AcquisitionCost=@Cost, IsActive=@IsActive
                WHERE InventoryItemId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Text("@Name", request.ItemName.Trim(), 200),
                SqlDataAccess.Text("@Identifier", request.ItemIdentifier, 100),
                SqlDataAccess.P("@Type", request.ItemType),
                SqlDataAccess.Text("@Unit", request.UnitOfMeasure.Trim(), 30),
                SqlDataAccess.Text("@Location", request.Location, 200),
                SqlDataAccess.Text("@Condition", request.ConditionName, 50),
                SqlDataAccess.P("@AcquiredDate", request.AcquiredDate?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Cost", request.AcquisitionCost),
                SqlDataAccess.P("@IsActive", request.IsActive));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "InventoryItems", id.ToString(),
                "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateInventoryItem")
        .WithSummary("Update inventory item details.");

        staff.MapDelete("/inventory/items/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT InventoryItemId AS id, ItemName AS itemName, ItemIdentifier AS itemIdentifier FROM dbo.InventoryItems WHERE InventoryItemId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var movementCount = await CoreEndpoints.ExecuteScalarAsync(connection, transaction,
                "SELECT COUNT(*) FROM dbo.InventoryMovements WHERE InventoryItemId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (movementCount != 0)
                throw new InvalidOperationException("This inventory item cannot be deleted because stock movements depend on it.");
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.InventoryItems WHERE InventoryItemId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "InventoryItems", id.ToString(),
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapGet("/inventory/movements", async (
            int? itemId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT m.InventoryMovementId AS id, m.InventoryItemId AS itemId,
                    i.ItemName AS itemName, m.MovementDate AS movementDate,
                    m.MovementType AS movementType, m.Quantity AS quantity,
                    m.ResponsiblePerson AS responsiblePerson, m.FromLocation AS fromLocation,
                    m.ToLocation AS toLocation, m.Remarks AS remarks
                FROM dbo.InventoryMovements AS m
                INNER JOIN dbo.InventoryItems AS i ON i.InventoryItemId=m.InventoryItemId
                WHERE @ItemId IS NULL OR m.InventoryItemId=@ItemId
                ORDER BY m.MovementDate DESC, m.InventoryMovementId DESC;
                """, ct, null, SqlDataAccess.P("@ItemId", itemId)))
            .WithName("ListInventoryMovements")
            .WithSummary("List stock additions, transfers, opening counts, and disposals.");

        staff.MapPost("/inventory/items/{itemId:int}/movements", async Task<IResult> (
            int itemId,
            InventoryMovementRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.InventoryItemId != itemId)
                throw new ArgumentException("Inventory item ID in the request does not match the selected item.");
            if (request.MovementType == "TRANSFER"
                && (string.IsNullOrWhiteSpace(request.FromLocation) || string.IsNullOrWhiteSpace(request.ToLocation)))
                throw new ArgumentException("Transfers require both a source location and a destination location.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable, ct);
            var currentQuantity = await GetStockAsync(connection, transaction, itemId, ct);
            if (request.MovementType == "DISPOSAL" && request.Quantity > currentQuantity)
                throw new InvalidOperationException("Disposal quantity exceeds current stock.");
            var movementId = await InsertMovementAsync(connection, transaction, """
                INSERT INTO dbo.InventoryMovements
                    (InventoryItemId, MovementDate, MovementType, Quantity, ResponsiblePerson,
                     FromLocation, ToLocation, Remarks, RecordedByUserId)
                OUTPUT INSERTED.InventoryMovementId
                VALUES (@ItemId, @Date, @Type, @Quantity, @Person, @From, @To, @Remarks, @UserId);
                """, ct,
                SqlDataAccess.P("@ItemId", itemId),
                SqlDataAccess.P("@Date", request.MovementDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Type", request.MovementType),
                SqlDataAccess.Decimal("@Quantity", request.Quantity, 19, 3),
                SqlDataAccess.Text("@Person", request.ResponsiblePerson, 200),
                SqlDataAccess.Text("@From", request.FromLocation, 200),
                SqlDataAccess.Text("@To", request.ToLocation, 200),
                SqlDataAccess.Text("@Remarks", request.Remarks, 1000),
                SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user)));
            if (request.MovementType == "TRANSFER")
            {
                await CoreEndpoints.ExecuteAsync(connection, transaction,
                    "UPDATE dbo.InventoryItems SET Location=@Location WHERE InventoryItemId=@Id;", ct,
                    SqlDataAccess.Text("@Location", request.ToLocation, 200),
                    SqlDataAccess.P("@Id", itemId));
            }

            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "InventoryMovements", movementId.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/inventory/items/{itemId}/movements", new { itemId });
        })
        .WithName("CreateInventoryMovement")
        .WithSummary("Record a stock addition, transfer, or disposal.");

        staff.MapGet("/staff/attendance", async (
            int? staffId,
            DateOnly? from,
            DateOnly? to,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            if (from.HasValue && to.HasValue && to < from)
                throw new ArgumentException("Attendance end date cannot be before start date.");
            return await db.QueryAsync("""
                SELECT a.StaffAttendanceId AS id, a.StaffId AS staffId, st.FullName AS staffName,
                    a.AttendanceDate AS attendanceDate, a.AttendanceStatusCode AS statusCode,
                    s.StatusName AS statusName, s.IsPresent AS isPresent, a.Remarks AS remarks
                FROM dbo.StaffAttendance AS a
                INNER JOIN dbo.Staff AS st ON st.StaffId=a.StaffId
                INNER JOIN dbo.AttendanceStatuses AS s ON s.AttendanceStatusCode=a.AttendanceStatusCode
                WHERE (@StaffId IS NULL OR a.StaffId=@StaffId)
                  AND (@From IS NULL OR a.AttendanceDate >= @From)
                  AND (@To IS NULL OR a.AttendanceDate <= @To)
                ORDER BY a.AttendanceDate DESC, st.FullName;
                """, ct, null,
                SqlDataAccess.P("@StaffId", staffId),
                SqlDataAccess.P("@From", from?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@To", to?.ToDateTime(TimeOnly.MinValue)));
        })
        .WithName("ListAllStaffAttendance")
        .WithSummary("List attendance across staff and optionally filter by employee and date.");

        staff.MapGet("/staff", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT StaffId AS id, FullName AS fullName, Position AS position, Phone AS phone,
                    Email AS email, EmploymentStatus AS employmentStatus, StartDate AS startDate, EndDate AS endDate
                FROM dbo.Staff ORDER BY FullName;
                """, ct))
            .WithName("ListStaff")
            .WithSummary("List association employees.");

        staff.MapPost("/staff", async Task<IResult> (
            StaffRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateStaff(request);
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.Staff (FullName, Position, Phone, Email, EmploymentStatus, StartDate, EndDate)
                OUTPUT INSERTED.StaffId
                VALUES (@Name, @Position, @Phone, @Email, @Status, @Start, @End);
                """, connection, transaction);
            command.Parameters.AddRange(StaffParameters(request));
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "Staff", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/staff/{id}", new { id });
        })
        .WithName("CreateStaff")
        .WithSummary("Add an association employee.");

        staff.MapPut("/staff/{id:int}", async Task<IResult> (
            int id,
            StaffRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateStaff(request);
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT StaffId AS id, FullName AS fullName, Position AS position, EmploymentStatus AS employmentStatus FROM dbo.Staff WHERE StaffId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                UPDATE dbo.Staff SET FullName=@Name, Position=@Position, Phone=@Phone, Email=@Email,
                    EmploymentStatus=@Status, StartDate=@Start, EndDate=@End WHERE StaffId=@Id;
                """, connection, transaction);
            command.Parameters.AddRange(StaffParameters(request));
            command.Parameters.AddWithValue("@Id", id);
            await command.ExecuteNonQueryAsync(ct);
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "Staff", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateStaff")
        .WithSummary("Update association employee details.");

        staff.MapDelete("/staff/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT StaffId AS id, FullName AS fullName, EmploymentStatus AS employmentStatus FROM dbo.Staff WHERE StaffId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await CoreEndpoints.ExecuteScalarAsync(connection, transaction, """
                SELECT (SELECT COUNT(*) FROM dbo.StaffAttendance WHERE StaffId=@Id)
                     + (SELECT COUNT(*) FROM dbo.SalaryPayments WHERE StaffId=@Id)
                     + (SELECT COUNT(*) FROM dbo.LedgerEntries WHERE StaffId=@Id);
                """, ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0)
                throw new InvalidOperationException("This staff member cannot be deleted because attendance or salary records depend on them.");
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.Staff WHERE StaffId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "Staff", id.ToString(),
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapGet("/staff/attendance/statuses", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT AttendanceStatusCode AS code, StatusName AS name, IsPresent AS isPresent, IsActive AS isActive
                FROM dbo.AttendanceStatuses ORDER BY AttendanceStatusCode;
                """, ct))
            .WithName("ListAttendanceStatuses")
            .WithSummary("List configurable attendance codes.");

        staff.MapPost("/staff/attendance/statuses", async Task<IResult> (
            AttendanceStatusRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await using var command = new SqlCommand("""
                INSERT INTO dbo.AttendanceStatuses (AttendanceStatusCode, StatusName, IsPresent, IsActive)
                VALUES (@Code, @Name, @Present, @Active);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@Code", request.AttendanceStatusCode.Trim().ToUpperInvariant()),
                SqlDataAccess.Text("@Name", request.StatusName.Trim(), 50),
                SqlDataAccess.P("@Present", request.IsPresent),
                SqlDataAccess.P("@Active", request.IsActive)
            ]);
            await command.ExecuteNonQueryAsync(ct);
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "AttendanceStatuses",
                request.AttendanceStatusCode, "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/staff/attendance/statuses/{request.AttendanceStatusCode}", new { request.AttendanceStatusCode });
        })
        .WithName("CreateAttendanceStatus")
        .WithSummary("Add a configurable attendance status.");

        staff.MapDelete("/staff/attendance/statuses/{code}", async Task<IResult> (
            string code, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var normalizedCode = code.Trim().ToUpperInvariant();
            var old = await CoreEndpoints.FindAsync(db,
                "SELECT AttendanceStatusCode AS code, StatusName AS name, IsActive AS isActive FROM dbo.AttendanceStatuses WHERE AttendanceStatusCode=@Code;",
                ct, SqlDataAccess.P("@Code", normalizedCode));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await CoreEndpoints.ExecuteScalarAsync(connection, transaction,
                "SELECT COUNT(*) FROM dbo.StaffAttendance WHERE AttendanceStatusCode=@Code;",
                ct, SqlDataAccess.P("@Code", normalizedCode));
            if (dependent != 0)
                throw new InvalidOperationException("This attendance status cannot be deleted because attendance records use it.");
            await CoreEndpoints.ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.AttendanceStatuses WHERE AttendanceStatusCode=@Code;",
                ct, SqlDataAccess.P("@Code", normalizedCode));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "AttendanceStatuses", normalizedCode,
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapGet("/staff/{staffId:int}/attendance", async (
            int staffId,
            DateOnly? from,
            DateOnly? to,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            if (from.HasValue && to.HasValue && to < from)
                throw new ArgumentException("Attendance end date cannot be before start date.");
            return await db.QueryAsync("""
                SELECT a.StaffAttendanceId AS id, a.StaffId AS staffId,
                    a.AttendanceDate AS attendanceDate, a.AttendanceStatusCode AS statusCode,
                    s.StatusName AS statusName, s.IsPresent AS isPresent, a.Remarks AS remarks
                FROM dbo.StaffAttendance AS a
                INNER JOIN dbo.AttendanceStatuses AS s ON s.AttendanceStatusCode=a.AttendanceStatusCode
                WHERE a.StaffId=@StaffId AND (@From IS NULL OR a.AttendanceDate >= @From)
                  AND (@To IS NULL OR a.AttendanceDate <= @To)
                ORDER BY a.AttendanceDate DESC;
                """, ct, null,
                SqlDataAccess.P("@StaffId", staffId),
                SqlDataAccess.P("@From", from?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@To", to?.ToDateTime(TimeOnly.MinValue)));
        })
        .WithName("ListStaffAttendance")
        .WithSummary("List daily attendance by employee and date range.");

        staff.MapPost("/staff/{staffId:int}/attendance", async Task<IResult> (
            int staffId,
            AttendanceRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.StaffId != staffId)
                throw new ArgumentException("Staff ID in the request does not match the selected employee.");
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable, ct);
            await using var validStatus = new SqlCommand("""
                SELECT COUNT(*) FROM dbo.AttendanceStatuses
                WHERE AttendanceStatusCode=@Code AND IsActive=1;
                """, connection, transaction);
            validStatus.Parameters.AddWithValue("@Code", request.AttendanceStatusCode);
            if (Convert.ToInt32(await validStatus.ExecuteScalarAsync(ct)) == 0)
                throw new ArgumentException("Attendance status does not exist or is inactive.");

            var old = await FindAttendanceAsync(connection, transaction, staffId, request.AttendanceDate, ct);
            await CoreEndpoints.ExecuteAsync(connection, transaction, """
                UPDATE dbo.StaffAttendance SET AttendanceStatusCode=@Code, Remarks=@Remarks,
                    RecordedAtUtc=SYSUTCDATETIME(), RecordedByUserId=@UserId
                WHERE StaffId=@StaffId AND AttendanceDate=@Date;
                IF @@ROWCOUNT=0
                    INSERT INTO dbo.StaffAttendance (StaffId, AttendanceDate, AttendanceStatusCode, Remarks, RecordedByUserId)
                    VALUES (@StaffId, @Date, @Code, @Remarks, @UserId);
                """, ct,
                SqlDataAccess.P("@StaffId", staffId),
                SqlDataAccess.P("@Date", request.AttendanceDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Code", request.AttendanceStatusCode),
                SqlDataAccess.Text("@Remarks", request.Remarks, 500),
                SqlDataAccess.P("@UserId", CoreEndpoints.UserId(user)));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "StaffAttendance",
                $"{staffId}:{request.AttendanceDate:yyyy-MM-dd}", old is null ? "INSERT" : "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { staffId, request.AttendanceDate });
        })
        .WithName("UpsertStaffAttendance")
        .WithSummary("Record or correct one staff member's attendance for a day.");

        staff.MapGet("/staff/salaries", async (
            int? periodId,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT s.SalaryPaymentId AS id, s.StaffId AS staffId, st.FullName AS staffName,
                    s.BillingPeriodId AS periodId, p.PeriodName AS periodName,
                    e.TransactionDate AS paymentDate, e.Amount AS amount,
                    e.ReferenceNumber AS referenceNumber, e.Remarks AS remarks, e.IsVoided AS isVoided
                FROM dbo.SalaryPayments AS s
                INNER JOIN dbo.Staff AS st ON st.StaffId=s.StaffId
                INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=s.BillingPeriodId
                INNER JOIN dbo.LedgerEntries AS e ON e.LedgerEntryId=s.LedgerEntryId
                WHERE @PeriodId IS NULL OR s.BillingPeriodId=@PeriodId
                ORDER BY p.StartDate DESC, st.FullName;
                """, ct, null, SqlDataAccess.P("@PeriodId", periodId)))
            .WithName("ListSalaryPayments")
            .WithSummary("List salary payments by employee and billing period.");

        staff.MapPost("/staff/{staffId:int}/salaries", async Task<IResult> (
            int staffId,
            SalaryPaymentRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.StaffId != staffId)
                throw new ArgumentException("Staff ID in the request does not match the selected employee.");
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await FinancialEndpoints.EnsureOpenPeriodAsync(connection, transaction, request.BillingPeriodId, ct);
            await EnsureDateInPeriodAsync(connection, transaction, request.BillingPeriodId, request.PaymentDate, ct);
            await FinancialEndpoints.EnsureReceiptCategoryAsync(connection, transaction, "Staff salaries", "EXPENSE", ct);
            var categoryId = await FinancialEndpoints.GetCategoryIdAsync(connection, transaction, "Staff salaries", "EXPENSE", ct);
            var ledgerId = await FinancialEndpoints.InsertLedgerEntryAsync(connection, transaction,
                "EXPENSE", "SALARY", request.PaymentDate, request.BillingPeriodId, categoryId,
                null, staffId, "Salary payment", null, request.Amount, null, "SALARY",
                request.ReferenceNumber, request.Remarks, CoreEndpoints.UserId(user), ct);
            await using var insert = new SqlCommand("""
                INSERT INTO dbo.SalaryPayments (StaffId, BillingPeriodId, LedgerEntryId)
                OUTPUT INSERTED.SalaryPaymentId
                VALUES (@StaffId, @PeriodId, @LedgerId);
                """, connection, transaction);
            insert.Parameters.AddRange([
                SqlDataAccess.P("@StaffId", staffId),
                SqlDataAccess.P("@PeriodId", request.BillingPeriodId),
                SqlDataAccess.P("@LedgerId", ledgerId)
            ]);
            var salaryId = Convert.ToInt64(await insert.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, CoreEndpoints.UserId(user), "SalaryPayments", salaryId.ToString(),
                "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/staff/salaries/{salaryId}", new { id = salaryId, ledgerEntryId = ledgerId });
        })
        .WithName("RecordSalaryPayment")
        .WithSummary("Record a salary payment and matching expense ledger entry.");

        staff.MapGet("/reports/inventory", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT InventoryItemId AS id, ItemName AS itemName, ItemIdentifier AS itemIdentifier,
                    ItemType AS itemType, Location AS location, CurrentQuantity AS currentQuantity
                FROM dbo.vw_InventoryCurrentStock ORDER BY ItemName;
                """, ct))
            .WithName("InventoryReport")
            .WithSummary("View current inventory quantities.");

        staff.MapGet("/reports/attendance", async (
            int year,
            int month,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            if (month is < 1 or > 12 || year is < 2000 or > 9999)
                throw new ArgumentException("Select a valid attendance year and month.");
            return await db.QueryAsync("""
                SELECT StaffId AS staffId, FullName AS staffName,
                    AttendanceYear AS year, AttendanceMonth AS month,
                    RecordedDays AS recordedDays, PresentDays AS presentDays, NonPresentDays AS nonPresentDays
                FROM dbo.vw_StaffAttendanceSummary
                WHERE AttendanceYear=@Year AND AttendanceMonth=@Month ORDER BY FullName;
                """, ct, null,
                SqlDataAccess.P("@Year", year),
                SqlDataAccess.P("@Month", month));
        })
        .WithName("AttendanceReport")
        .WithSummary("View staff attendance summary for a selected month.");

        staff.MapGet("/reports/salaries", async (int periodId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT s.StaffId AS staffId, s.FullName AS staffName,
                    p.PeriodName AS periodName, e.Amount AS amount,
                    e.TransactionDate AS paymentDate, e.ReferenceNumber AS referenceNumber
                FROM dbo.SalaryPayments AS sp
                INNER JOIN dbo.Staff AS s ON s.StaffId=sp.StaffId
                INNER JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=sp.BillingPeriodId
                INNER JOIN dbo.LedgerEntries AS e ON e.LedgerEntryId=sp.LedgerEntryId
                WHERE sp.BillingPeriodId=@PeriodId AND e.IsVoided=0
                ORDER BY s.FullName;
                """, ct, null, SqlDataAccess.P("@PeriodId", periodId)))
        .RequireAuthorization("AdministratorOrAccounts")
        .WithName("SalaryReport")
        .WithSummary("View salary costs by staff for a billing period.");
    }

    private static async Task<decimal> GetStockAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int itemId,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT COALESCE(SUM(CASE
                WHEN MovementType IN ('OPENING','ADDITION') THEN Quantity
                WHEN MovementType='DISPOSAL' THEN -Quantity ELSE 0 END), 0)
            FROM dbo.InventoryMovements WITH (UPDLOCK, HOLDLOCK)
            WHERE InventoryItemId=@Id;
            """, connection, transaction);
        command.Parameters.AddWithValue("@Id", itemId);
        var value = await command.ExecuteScalarAsync(ct);
        return Convert.ToDecimal(value);
    }

    private static async Task<long> InsertMovementAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddRange(parameters);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct));
    }

    private static async Task<Dictionary<string, object?>?> FindAttendanceAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int staffId,
        DateOnly date,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT StaffAttendanceId AS id, StaffId AS staffId, AttendanceDate AS attendanceDate,
                AttendanceStatusCode AS statusCode, Remarks AS remarks
            FROM dbo.StaffAttendance WITH (UPDLOCK, HOLDLOCK)
            WHERE StaffId=@StaffId AND AttendanceDate=@Date;
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.P("@StaffId", staffId),
            SqlDataAccess.P("@Date", date.ToDateTime(TimeOnly.MinValue))
        ]);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < reader.FieldCount; index++)
        {
            result[reader.GetName(index)] = await reader.IsDBNullAsync(index, ct) ? null : reader.GetValue(index);
        }
        return result;
    }

    private static void ValidateStaff(StaffRequest request)
    {
        if (request.EndDate < request.StartDate)
            throw new ArgumentException("Employment end date cannot be before start date.");
    }

    private static SqlParameter[] StaffParameters(StaffRequest request) =>
    [
        SqlDataAccess.Text("@Name", request.FullName.Trim(), 200),
        SqlDataAccess.Text("@Position", request.Position, 100),
        SqlDataAccess.Text("@Phone", request.Phone, 40),
        SqlDataAccess.Text("@Email", request.Email, 254),
        SqlDataAccess.P("@Status", request.EmploymentStatus),
        SqlDataAccess.P("@Start", request.StartDate?.ToDateTime(TimeOnly.MinValue)),
        SqlDataAccess.P("@End", request.EndDate?.ToDateTime(TimeOnly.MinValue))
    ];

    private static async Task EnsureDateInPeriodAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int periodId,
        DateOnly date,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.BillingPeriods
            WHERE BillingPeriodId=@PeriodId AND @Date BETWEEN StartDate AND EndDate;
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.P("@PeriodId", periodId),
            SqlDataAccess.P("@Date", date.ToDateTime(TimeOnly.MinValue))
        ]);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) == 0)
            throw new ArgumentException("Payment date must be within its billing period.");
    }

}
