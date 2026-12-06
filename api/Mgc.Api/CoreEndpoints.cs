using System.Security.Claims;
using Mgc.Api.Data;
using Microsoft.Data.SqlClient;

namespace Mgc.Api;

public static class CoreEndpoints
{
    public static void MapCoreEndpoints(this WebApplication app)
    {
        var staff = app.MapGroup("/api").RequireAuthorization("Staff");

        staff.MapGet("/buildings", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT BuildingId AS id, BuildingCode AS code, BuildingName AS name, IsActive AS isActive
                FROM dbo.Buildings ORDER BY BuildingCode;
                """, ct))
            .WithName("ListBuildings")
            .WithSummary("List configured buildings.");

        staff.MapPost("/buildings", async Task<IResult> (
            BuildingRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await using var command = new SqlCommand("""
                INSERT INTO dbo.Buildings (BuildingCode, BuildingName, IsActive)
                OUTPUT INSERTED.BuildingId
                VALUES (@Code, @Name, @IsActive);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.Text("@Code", request.BuildingCode.Trim(), 30),
                SqlDataAccess.Text("@Name", request.BuildingName.Trim(), 150),
                SqlDataAccess.P("@IsActive", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "Buildings", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/buildings/{id}", new { id });
        })
        .WithName("CreateBuilding")
        .WithSummary("Create a building.");

        staff.MapPut("/buildings/{id:int}", async Task<IResult> (
            int id,
            BuildingRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT BuildingId AS id, BuildingCode AS code, BuildingName AS name, IsActive AS isActive FROM dbo.Buildings WHERE BuildingId = @Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Buildings SET BuildingCode=@Code, BuildingName=@Name, IsActive=@IsActive WHERE BuildingId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Text("@Code", request.BuildingCode.Trim(), 30),
                SqlDataAccess.Text("@Name", request.BuildingName.Trim(), 150),
                SqlDataAccess.P("@IsActive", request.IsActive));
            await audit.RecordAsync(transaction, UserId(user), "Buildings", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateBuilding")
        .WithSummary("Update building details.");

        staff.MapGet("/flats", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT f.FlatId AS id, f.BuildingId AS buildingId, b.BuildingCode AS buildingCode,
                    f.FlatNumber AS flatNumber, f.FloorLabel AS floorLabel, f.IsActive AS isActive
                FROM dbo.Flats AS f INNER JOIN dbo.Buildings AS b ON b.BuildingId=f.BuildingId
                ORDER BY b.BuildingCode, f.FlatNumber;
                """, ct))
            .WithName("ListFlats")
            .WithSummary("List flats with their building identifiers.");

        staff.MapPost("/flats", async Task<IResult> (
            FlatRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.Flats (BuildingId, FlatNumber, FloorLabel, IsActive)
                OUTPUT INSERTED.FlatId
                VALUES (@BuildingId, @FlatNumber, @FloorLabel, @IsActive);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@BuildingId", request.BuildingId),
                SqlDataAccess.Text("@FlatNumber", request.FlatNumber.Trim(), 30),
                SqlDataAccess.Text("@FloorLabel", request.FloorLabel, 30),
                SqlDataAccess.P("@IsActive", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "Flats", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/flats/{id}", new { id });
        })
        .WithName("CreateFlat")
        .WithSummary("Create a flat in a building.");

        staff.MapPut("/flats/{id:int}", async Task<IResult> (
            int id,
            FlatRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT FlatId AS id, BuildingId AS buildingId, FlatNumber AS flatNumber, FloorLabel AS floorLabel, IsActive AS isActive FROM dbo.Flats WHERE FlatId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Flats SET BuildingId=@BuildingId, FlatNumber=@FlatNumber,
                    FloorLabel=@FloorLabel, IsActive=@IsActive WHERE FlatId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.P("@BuildingId", request.BuildingId),
                SqlDataAccess.Text("@FlatNumber", request.FlatNumber.Trim(), 30),
                SqlDataAccess.Text("@FloorLabel", request.FloorLabel, 30),
                SqlDataAccess.P("@IsActive", request.IsActive));
            await audit.RecordAsync(transaction, UserId(user), "Flats", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateFlat")
        .WithSummary("Update flat details.");

        staff.MapGet("/contacts", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT ContactId AS id, FullName AS fullName, Phone AS phone, Email AS email,
                    MailingAddress AS mailingAddress, IsActive AS isActive
                FROM dbo.Contacts ORDER BY FullName;
                """, ct))
            .WithName("ListContacts")
            .WithSummary("List owners, residents, and association contacts.");

        staff.MapPost("/contacts", async Task<IResult> (
            ContactRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.Contacts (FullName, Phone, Email, MailingAddress, IsActive)
                OUTPUT INSERTED.ContactId
                VALUES (@Name, @Phone, @Email, @Address, @Active);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.Text("@Name", request.FullName.Trim(), 200),
                SqlDataAccess.Text("@Phone", request.Phone, 40),
                SqlDataAccess.Text("@Email", request.Email, 254),
                SqlDataAccess.Text("@Address", request.MailingAddress, 500),
                SqlDataAccess.P("@Active", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "Contacts", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/contacts/{id}", new { id });
        })
        .WithName("CreateContact")
        .WithSummary("Create an association contact.");

        staff.MapPut("/contacts/{id:int}", async Task<IResult> (
            int id,
            ContactRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT ContactId AS id, FullName AS fullName, Phone AS phone, Email AS email, MailingAddress AS mailingAddress, IsActive AS isActive FROM dbo.Contacts WHERE ContactId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.Contacts SET FullName=@Name, Phone=@Phone, Email=@Email,
                    MailingAddress=@Address, IsActive=@Active WHERE ContactId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Text("@Name", request.FullName.Trim(), 200),
                SqlDataAccess.Text("@Phone", request.Phone, 40),
                SqlDataAccess.Text("@Email", request.Email, 254),
                SqlDataAccess.Text("@Address", request.MailingAddress, 500),
                SqlDataAccess.P("@Active", request.IsActive));
            await audit.RecordAsync(transaction, UserId(user), "Contacts", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateContact")
        .WithSummary("Update a contact.");

        staff.MapGet("/flats/{flatId:int}/contacts", async (int flatId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT fc.FlatContactId AS id, fc.FlatId AS flatId, fc.ContactId AS contactId,
                    c.FullName AS fullName, c.Phone AS phone, c.Email AS email,
                    fc.RelationshipType AS relationshipType, fc.IsPrimary AS isPrimary,
                    fc.StartDate AS startDate, fc.EndDate AS endDate
                FROM dbo.FlatContacts AS fc
                INNER JOIN dbo.Contacts AS c ON c.ContactId=fc.ContactId
                WHERE fc.FlatId=@FlatId ORDER BY fc.IsPrimary DESC, c.FullName;
                """, ct, null, SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListFlatContacts")
            .WithSummary("List current and previous contacts for a flat.");

        staff.MapPost("/flats/{flatId:int}/contacts", async Task<IResult> (
            int flatId,
            FlatContactRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.EndDate is not null && request.EndDate < request.StartDate)
                throw new ArgumentException("Contact end date cannot be before start date.");

            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.FlatContacts
                    (FlatId, ContactId, RelationshipType, IsPrimary, StartDate, EndDate)
                OUTPUT INSERTED.FlatContactId
                VALUES (@FlatId, @ContactId, @Type, @IsPrimary, @StartDate, @EndDate);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@ContactId", request.ContactId),
                SqlDataAccess.Text("@Type", request.RelationshipType.Trim(), 30),
                SqlDataAccess.P("@IsPrimary", request.IsPrimary),
                SqlDataAccess.P("@StartDate", request.StartDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@EndDate", request.EndDate?.ToDateTime(TimeOnly.MinValue))
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "FlatContacts", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/flats/{flatId}/contacts/{id}", new { id });
        })
        .WithName("AssignFlatContact")
        .WithSummary("Assign an owner or resident to a flat.");

        staff.MapGet("/flat-contacts", async (int? flatId, SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT fc.FlatContactId AS id, fc.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    fc.ContactId AS contactId, c.FullName AS fullName, fc.RelationshipType AS relationshipType,
                    fc.IsPrimary AS isPrimary, fc.StartDate AS startDate, fc.EndDate AS endDate
                FROM dbo.FlatContacts AS fc
                INNER JOIN dbo.Flats AS f ON f.FlatId=fc.FlatId
                INNER JOIN dbo.Contacts AS c ON c.ContactId=fc.ContactId
                WHERE @FlatId IS NULL OR fc.FlatId=@FlatId
                ORDER BY f.FlatNumber, fc.IsPrimary DESC, c.FullName;
                """, ct, null, SqlDataAccess.P("@FlatId", flatId)))
            .WithName("ListFlatContactAssignments")
            .WithSummary("List owner and resident assignments.");

        staff.MapPost("/flat-contacts", async Task<IResult> (
            int flatId,
            FlatContactRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.EndDate is not null && request.EndDate < request.StartDate)
                throw new ArgumentException("Contact end date cannot be before start date.");
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var duplicate = await ExecuteScalarAsync(connection, transaction,
                "SELECT COUNT(*) FROM dbo.FlatContacts WHERE FlatId=@FlatId AND ContactId=@ContactId;",
                ct,
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@ContactId", request.ContactId));
            if (duplicate != 0)
                throw new InvalidOperationException("This contact is already assigned to the selected flat.");
            var command = new SqlCommand("""
                INSERT INTO dbo.FlatContacts
                    (FlatId, ContactId, RelationshipType, IsPrimary, StartDate, EndDate)
                OUTPUT INSERTED.FlatContactId
                VALUES (@FlatId, @ContactId, @Type, @IsPrimary, @StartDate, @EndDate);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@ContactId", request.ContactId),
                SqlDataAccess.Text("@Type", request.RelationshipType.Trim(), 30),
                SqlDataAccess.P("@IsPrimary", request.IsPrimary),
                SqlDataAccess.P("@StartDate", request.StartDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@EndDate", request.EndDate?.ToDateTime(TimeOnly.MinValue))
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "FlatContacts", id.ToString(), "INSERT", null,
                new { flatId, request.ContactId, request.RelationshipType, request.IsPrimary, request.StartDate, request.EndDate }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/flat-contacts/{id}", new { id });
        })
        .WithName("CreateFlatContactAssignment")
        .WithSummary("Assign an existing contact to a flat.");

        staff.MapPut("/flat-contacts/{id:int}", async Task<IResult> (
            int id,
            int flatId,
            FlatContactRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            SqlDataAccess db,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            if (request.EndDate is not null && request.EndDate < request.StartDate)
                throw new ArgumentException("Contact end date cannot be before start date.");
            var old = await FindAsync(db,
                """
                SELECT fc.FlatContactId AS id, fc.FlatId AS flatId, fc.ContactId AS contactId,
                    fc.RelationshipType AS relationshipType, fc.IsPrimary AS isPrimary,
                    fc.StartDate AS startDate, fc.EndDate AS endDate
                FROM dbo.FlatContacts AS fc WHERE fc.FlatContactId=@Id;
                """,
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var duplicate = await ExecuteScalarAsync(connection, transaction,
                """
                SELECT COUNT(*) FROM dbo.FlatContacts
                WHERE FlatId=@FlatId AND ContactId=@ContactId AND FlatContactId<>@Id;
                """,
                ct,
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@ContactId", request.ContactId),
                SqlDataAccess.P("@Id", id));
            if (duplicate != 0)
                throw new InvalidOperationException("This contact is already assigned to the selected flat.");
            await ExecuteAsync(connection, transaction,
                """
                UPDATE dbo.FlatContacts SET FlatId=@FlatId, ContactId=@ContactId,
                    RelationshipType=@Type, IsPrimary=@IsPrimary, StartDate=@StartDate, EndDate=@EndDate
                WHERE FlatContactId=@Id;
                """,
                ct,
                SqlDataAccess.P("@FlatId", flatId),
                SqlDataAccess.P("@ContactId", request.ContactId),
                SqlDataAccess.Text("@Type", request.RelationshipType.Trim(), 30),
                SqlDataAccess.P("@IsPrimary", request.IsPrimary),
                SqlDataAccess.P("@StartDate", request.StartDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@EndDate", request.EndDate?.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "FlatContacts", id.ToString(),
                "UPDATE", old, new { flatId, request.ContactId, request.RelationshipType, request.IsPrimary, request.StartDate, request.EndDate }, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateFlatContactAssignment")
        .WithSummary("Update a flat contact assignment.");

        staff.MapDelete("/flat-contacts/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db,
                """
                SELECT fc.FlatContactId AS id, fc.FlatId AS flatId, fc.ContactId AS contactId,
                    fc.RelationshipType AS relationshipType, fc.IsPrimary AS isPrimary
                FROM dbo.FlatContacts AS fc WHERE fc.FlatContactId=@Id;
                """,
                ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction,
                "DELETE FROM dbo.FlatContacts WHERE FlatContactId=@Id;",
                ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "FlatContacts", id.ToString(),
                "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        })
        .WithName("DeleteFlatContactAssignment")
        .WithSummary("Delete a flat contact assignment.");

        staff.MapGet("/periods", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT p.BillingPeriodId AS id, p.PeriodName AS name, p.StartDate AS startDate,
                    p.EndDate AS endDate, p.IsClosed AS isClosed, COALESCE(o.OpeningBalance, 0) AS openingBalance
                FROM dbo.BillingPeriods AS p
                LEFT JOIN dbo.PeriodOpeningBalances AS o ON o.BillingPeriodId=p.BillingPeriodId
                ORDER BY p.StartDate DESC;
                """, ct))
            .WithName("ListPeriods")
            .WithSummary("List billing periods and opening balances.");

        staff.MapPost("/periods", async Task<IResult> (
            BillingPeriodRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateDateRange(request.StartDate, request.EndDate, "Billing period");
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await EnsureNoOverlappingPeriodAsync(connection, transaction, request.StartDate, request.EndDate, null, ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.BillingPeriods (PeriodName, StartDate, EndDate, IsClosed)
                OUTPUT INSERTED.BillingPeriodId
                VALUES (@Name, @Start, @End, @Closed);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.Text("@Name", request.PeriodName.Trim(), 50),
                SqlDataAccess.P("@Start", request.StartDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@End", request.EndDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Closed", request.IsClosed)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await ExecuteAsync(connection, transaction, """
                INSERT INTO dbo.PeriodOpeningBalances (BillingPeriodId, OpeningBalance, RecordedByUserId)
                VALUES (@Id, @OpeningBalance, @UserId);
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Decimal("@OpeningBalance", request.OpeningBalance),
                SqlDataAccess.P("@UserId", UserId(user)));
            await audit.RecordAsync(transaction, UserId(user), "BillingPeriods", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/periods/{id}", new { id });
        })
        .WithName("CreatePeriod")
        .WithSummary("Create a non-overlapping billing period.");

        staff.MapPut("/periods/{id:int}", async Task<IResult> (
            int id,
            BillingPeriodRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            ValidateDateRange(request.StartDate, request.EndDate, "Billing period");
            var old = await FindAsync(db, "SELECT BillingPeriodId AS id, PeriodName AS name, StartDate AS startDate, EndDate AS endDate, IsClosed AS isClosed FROM dbo.BillingPeriods WHERE BillingPeriodId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await EnsureNoOverlappingPeriodAsync(connection, transaction, request.StartDate, request.EndDate, id, ct);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.BillingPeriods SET PeriodName=@Name, StartDate=@Start, EndDate=@End, IsClosed=@Closed
                WHERE BillingPeriodId=@Id;
                UPDATE dbo.PeriodOpeningBalances SET OpeningBalance=@OpeningBalance, RecordedByUserId=@UserId
                WHERE BillingPeriodId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Text("@Name", request.PeriodName.Trim(), 50),
                SqlDataAccess.P("@Start", request.StartDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@End", request.EndDate.ToDateTime(TimeOnly.MinValue)),
                SqlDataAccess.P("@Closed", request.IsClosed),
                SqlDataAccess.Decimal("@OpeningBalance", request.OpeningBalance),
                SqlDataAccess.P("@UserId", UserId(user)));
            await audit.RecordAsync(transaction, UserId(user), "BillingPeriods", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdatePeriod")
        .WithSummary("Update a billing period and its opening balance.");

        staff.MapGet("/categories", async (SqlDataAccess db, CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT LedgerCategoryId AS id, CategoryName AS name, EntryType AS entryType, IsActive AS isActive
                FROM dbo.LedgerCategories ORDER BY EntryType, CategoryName;
                """, ct))
            .WithName("ListCategories")
            .WithSummary("List configurable income and expense categories.");

        staff.MapPost("/categories", async Task<IResult> (
            LedgerCategoryRequest request,
            ClaimsPrincipal user,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var command = new SqlCommand("""
                INSERT INTO dbo.LedgerCategories (CategoryName, EntryType, IsActive)
                OUTPUT INSERTED.LedgerCategoryId
                VALUES (@Name, @Type, @Active);
                """, connection, transaction);
            command.Parameters.AddRange([
                SqlDataAccess.Text("@Name", request.CategoryName.Trim(), 100),
                SqlDataAccess.P("@Type", request.EntryType),
                SqlDataAccess.P("@Active", request.IsActive)
            ]);
            var id = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
            await audit.RecordAsync(transaction, UserId(user), "LedgerCategories", id.ToString(), "INSERT", null, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Created($"/api/categories/{id}", new { id });
        })
        .WithName("CreateCategory")
        .WithSummary("Add an income or expense category.");

        staff.MapPut("/categories/{id:int}", async Task<IResult> (
            int id,
            LedgerCategoryRequest request,
            ClaimsPrincipal user,
            SqlDataAccess db,
            ISqlConnectionFactory connections,
            IAuditLogService audit,
            CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT LedgerCategoryId AS id, CategoryName AS name, EntryType AS entryType, IsActive AS isActive FROM dbo.LedgerCategories WHERE LedgerCategoryId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction, """
                UPDATE dbo.LedgerCategories SET CategoryName=@Name, EntryType=@Type, IsActive=@Active
                WHERE LedgerCategoryId=@Id;
                """, ct,
                SqlDataAccess.P("@Id", id),
                SqlDataAccess.Text("@Name", request.CategoryName.Trim(), 100),
                SqlDataAccess.P("@Type", request.EntryType),
                SqlDataAccess.P("@Active", request.IsActive));
            await audit.RecordAsync(transaction, UserId(user), "LedgerCategories", id.ToString(), "UPDATE", old, request, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.Ok(new { id });
        })
        .WithName("UpdateCategory")
        .WithSummary("Update a ledger category.");

        staff.MapDelete("/buildings/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT BuildingId AS id, BuildingCode AS code, BuildingName AS name FROM dbo.Buildings WHERE BuildingId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await ExecuteScalarAsync(connection, transaction, "SELECT COUNT(*) FROM dbo.Flats WHERE BuildingId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0) throw new InvalidOperationException("This building cannot be deleted because flats are assigned to it.");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.Buildings WHERE BuildingId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "Buildings", id.ToString(), "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapDelete("/flats/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT FlatId AS id, BuildingId AS buildingId, FlatNumber AS flatNumber FROM dbo.Flats WHERE FlatId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await ExecuteScalarAsync(connection, transaction, """
                SELECT (SELECT COUNT(*) FROM dbo.FlatContacts WHERE FlatId=@Id)
                     + (SELECT COUNT(*) FROM dbo.UserFlatAccess WHERE FlatId=@Id)
                     + (SELECT COUNT(*) FROM dbo.LedgerEntries WHERE FlatId=@Id)
                     + (SELECT COUNT(*) FROM dbo.GasMeters WHERE FlatId=@Id)
                     + (SELECT COUNT(*) FROM dbo.ServiceChargeBills WHERE FlatId=@Id)
                     + (SELECT COUNT(*) FROM dbo.GasBills WHERE FlatId=@Id);
                """, ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0) throw new InvalidOperationException("This flat cannot be deleted because other records depend on it.");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.Flats WHERE FlatId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "Flats", id.ToString(), "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapDelete("/contacts/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT ContactId AS id, FullName AS fullName, Phone AS phone, Email AS email FROM dbo.Contacts WHERE ContactId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await ExecuteScalarAsync(connection, transaction, """
                SELECT (SELECT COUNT(*) FROM dbo.FlatContacts WHERE ContactId=@Id)
                     + (SELECT COUNT(*) FROM dbo.UserAccounts WHERE ContactId=@Id)
                     + (SELECT COUNT(*) FROM dbo.NotificationLogs WHERE ContactId=@Id);
                """, ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0) throw new InvalidOperationException("This contact cannot be deleted because other records depend on it.");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.Contacts WHERE ContactId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "Contacts", id.ToString(), "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapDelete("/periods/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT BillingPeriodId AS id, PeriodName AS name FROM dbo.BillingPeriods WHERE BillingPeriodId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await ExecuteScalarAsync(connection, transaction, """
                SELECT (SELECT COUNT(*) FROM dbo.LedgerEntries WHERE BillingPeriodId=@Id)
                     + (SELECT COUNT(*) FROM dbo.ServiceChargeBills WHERE BillingPeriodId=@Id)
                     + (SELECT COUNT(*) FROM dbo.GasBills WHERE BillingPeriodId=@Id)
                     + (SELECT COUNT(*) FROM dbo.SalaryPayments WHERE BillingPeriodId=@Id)
                     + (SELECT COUNT(*) FROM dbo.NotificationLogs WHERE BillingPeriodId=@Id);
                """, ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0) throw new InvalidOperationException("This period cannot be deleted because bills or other records depend on it.");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.PeriodOpeningBalances WHERE BillingPeriodId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.BillingPeriods WHERE BillingPeriodId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "BillingPeriods", id.ToString(), "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        staff.MapDelete("/categories/{id:int}", async Task<IResult> (
            int id, ClaimsPrincipal user, ISqlConnectionFactory connections, SqlDataAccess db,
            IAuditLogService audit, CancellationToken ct) =>
        {
            var old = await FindAsync(db, "SELECT LedgerCategoryId AS id, CategoryName AS name, EntryType AS entryType FROM dbo.LedgerCategories WHERE LedgerCategoryId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (old is null) return TypedResults.NotFound();
            await using var connection = await connections.OpenConnectionAsync(ct);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
            var dependent = await ExecuteScalarAsync(connection, transaction, "SELECT COUNT(*) FROM dbo.LedgerEntries WHERE LedgerCategoryId=@Id;", ct, SqlDataAccess.P("@Id", id));
            if (dependent != 0) throw new InvalidOperationException("This category cannot be deleted because ledger entries use it.");
            await ExecuteAsync(connection, transaction, "DELETE FROM dbo.LedgerCategories WHERE LedgerCategoryId=@Id;", ct, SqlDataAccess.P("@Id", id));
            await audit.RecordAsync(transaction, UserId(user), "LedgerCategories", id.ToString(), "DELETE", old, null, ct);
            await transaction.CommitAsync(ct);
            return TypedResults.NoContent();
        });

        app.MapGet("/api/my/flat", async Task<IResult> (
            ClaimsPrincipal user,
            SqlDataAccess db,
            CancellationToken ct) =>
        {
            if (!user.IsInRole("FlatOwner")) return TypedResults.Forbid();
            var userId = UserId(user);
            var flats = await db.QueryAsync("""
                SELECT f.FlatId AS id, f.FlatNumber AS flatNumber, b.BuildingName AS buildingName
                FROM dbo.UserFlatAccess AS a
                INNER JOIN dbo.Flats AS f ON f.FlatId=a.FlatId
                INNER JOIN dbo.Buildings AS b ON b.BuildingId=f.BuildingId
                WHERE a.UserId=@UserId AND f.IsActive=1;
                """, ct, null, SqlDataAccess.P("@UserId", userId));
            if (flats.Count == 0) throw new KeyNotFoundException("No flat is assigned to this owner account.");
            return TypedResults.Ok(flats);
        })
        .RequireAuthorization("FlatOwner")
        .WithName("GetOwnerPortal")
        .WithSummary("View only bills and balances for the signed-in owner's assigned flats.");

        app.MapGet("/api/my/service-charges", async (
            ClaimsPrincipal user,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT b.ServiceChargeBillId AS id, b.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    b.PeriodName AS periodName, b.AmountBilled AS amountBilled,
                    b.AmountPaid AS amountPaid, b.OutstandingAmount AS outstandingAmount
                FROM dbo.vw_ServiceChargeBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE EXISTS (SELECT 1 FROM dbo.UserFlatAccess AS a
                    WHERE a.UserId=@UserId AND a.FlatId=b.FlatId)
                ORDER BY b.BillingPeriodId DESC, f.FlatNumber;
                """, ct, null, SqlDataAccess.P("@UserId", UserId(user))))
            .RequireAuthorization("FlatOwner")
            .WithName("OwnerServiceChargeBills")
            .WithSummary("View service-charge bills only for flats assigned to the signed-in owner.");

        app.MapGet("/api/my/gas-bills", async (
            ClaimsPrincipal user,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT b.GasBillId AS id, b.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    b.PeriodName AS periodName, b.ConsumptionM3 AS consumptionM3,
                    b.TotalAmount AS totalAmount, b.AmountPaid AS amountPaid,
                    b.OutstandingAmount AS outstandingAmount
                FROM dbo.vw_GasBillBalances AS b
                INNER JOIN dbo.Flats AS f ON f.FlatId=b.FlatId
                WHERE EXISTS (SELECT 1 FROM dbo.UserFlatAccess AS a
                    WHERE a.UserId=@UserId AND a.FlatId=b.FlatId)
                ORDER BY b.BillingPeriodId DESC, f.FlatNumber;
                """, ct, null, SqlDataAccess.P("@UserId", UserId(user))))
            .RequireAuthorization("FlatOwner")
            .WithName("OwnerGasBills")
            .WithSummary("View gas bills only for flats assigned to the signed-in owner.");

        app.MapGet("/api/my/payments", async (
            ClaimsPrincipal user,
            SqlDataAccess db,
            CancellationToken ct) =>
            await db.QueryAsync("""
                SELECT e.LedgerEntryId AS id, e.FlatId AS flatId, f.FlatNumber AS flatNumber,
                    p.PeriodName AS periodName, e.TransactionDate AS transactionDate,
                    e.Amount AS amount, e.ReceiptNumber AS receiptNumber, e.SourceType AS sourceType
                FROM dbo.LedgerEntries AS e
                INNER JOIN dbo.Flats AS f ON f.FlatId=e.FlatId
                LEFT JOIN dbo.BillingPeriods AS p ON p.BillingPeriodId=e.BillingPeriodId
                WHERE e.IsVoided=0 AND EXISTS (SELECT 1 FROM dbo.UserFlatAccess AS a
                    WHERE a.UserId=@UserId AND a.FlatId=e.FlatId)
                  AND e.SourceType IN ('SERVICE_CHARGE', 'GAS_BILL')
                ORDER BY e.TransactionDate DESC;
                """, ct, null, SqlDataAccess.P("@UserId", UserId(user))))
            .RequireAuthorization("FlatOwner")
            .WithName("OwnerPaymentHistory")
            .WithSummary("View payment receipts only for flats assigned to the signed-in owner.");
    }

    internal static int UserId(ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!,
            System.Globalization.CultureInfo.InvariantCulture);

    internal static void ValidateDateRange(DateOnly start, DateOnly end, string label)
    {
        if (end < start) throw new ArgumentException($"{label} end date cannot be before its start date.");
    }

    internal static async Task EnsureNoOverlappingPeriodAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        DateOnly start,
        DateOnly end,
        int? excludeId,
        CancellationToken ct)
    {
        await using var command = new SqlCommand("""
            SELECT COUNT(*) FROM dbo.BillingPeriods
            WHERE (@ExcludeId IS NULL OR BillingPeriodId <> @ExcludeId)
              AND @Start <= EndDate AND @End >= StartDate;
            """, connection, transaction);
        command.Parameters.AddRange([
            SqlDataAccess.P("@ExcludeId", excludeId),
            SqlDataAccess.P("@Start", start.ToDateTime(TimeOnly.MinValue)),
            SqlDataAccess.P("@End", end.ToDateTime(TimeOnly.MinValue))
        ]);
        if (Convert.ToInt32(await command.ExecuteScalarAsync(ct)) != 0)
        {
            throw new InvalidOperationException("Billing periods cannot overlap.");
        }
    }

    internal static async Task<Dictionary<string, object?>?> FindAsync(
        SqlDataAccess db,
        string sql,
        CancellationToken ct,
        params SqlParameter[] parameters)
    {
        var rows = await db.QueryAsync(sql, ct, null, parameters);
        return rows.Count == 0 ? null : rows[0];
    }

    internal static async Task ExecuteAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddRange(parameters);
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<int> ExecuteScalarAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.AddRange(parameters);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    internal static int? OptionalUserId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;
}

internal static class SqlCommandExtensions
{
    public static SqlCommand WithParameters(this SqlCommand command, params SqlParameter[] parameters)
    {
        command.Parameters.AddRange(parameters);
        return command;
    }
}
