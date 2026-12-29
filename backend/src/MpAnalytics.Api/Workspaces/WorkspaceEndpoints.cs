using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using MpAnalytics.Api.Audit;
using MpAnalytics.Contracts.Workspaces;
using MpAnalytics.Core.Audit;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Api.Workspaces;

public static class WorkspaceEndpoints
{
    public static RouteGroupBuilder MapWorkspaceEndpoints(this RouteGroupBuilder group)
    {
        var workspaces = group.MapGroup("/workspaces").RequireAuthorization();

        workspaces.MapGet("", ListAsync)
            .WithName("ListWorkspaces")
            .WithTags("Workspaces");
        workspaces.MapPost("", CreateAsync)
            .WithName("CreateWorkspace")
            .WithTags("Workspaces");
        workspaces.MapGet("/{workspaceId:guid}", GetAsync)
            .WithName("GetWorkspace")
            .WithTags("Workspaces");
        workspaces.MapPatch("/{workspaceId:guid}", RenameAsync)
            .WithName("RenameWorkspace")
            .WithTags("Workspaces");
        workspaces.MapDelete("/{workspaceId:guid}", DeleteAsync)
            .WithName("DeleteWorkspace")
            .WithTags("Workspaces");
        workspaces.MapGet("/{workspaceId:guid}/members", ListMembersAsync)
            .WithName("ListWorkspaceMembers")
            .WithTags("Workspaces");
        workspaces.MapPost("/{workspaceId:guid}/members", AddMemberAsync)
            .WithName("AddWorkspaceMember")
            .WithTags("Workspaces");
        workspaces.MapPatch("/{workspaceId:guid}/members/{userId:guid}", ChangeMemberRoleAsync)
            .WithName("ChangeWorkspaceMemberRole")
            .WithTags("Workspaces");
        workspaces.MapDelete("/{workspaceId:guid}/members/{userId:guid}", RemoveMemberAsync)
            .WithName("RemoveWorkspaceMember")
            .WithTags("Workspaces");
        workspaces.MapPost("/{workspaceId:guid}/leave", LeaveAsync)
            .WithName("LeaveWorkspace")
            .WithTags("Workspaces");
        workspaces.MapPost("/{workspaceId:guid}/transfer-ownership", TransferOwnershipAsync)
            .WithName("TransferWorkspaceOwnership")
            .WithTags("Workspaces");

        return group;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal,
        WorkspaceService service,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var memberships = await service.ListMembershipsAsync(userId, cancellationToken);
        return Results.Ok(memberships
            .Select(membership => new WorkspaceMembershipResponse(
                membership.WorkspaceId,
                membership.WorkspaceName,
                WorkspaceRoles.ToDbString(membership.Role)))
            .ToList());
    }

    private static async Task<IResult> CreateAsync(
        CreateWorkspaceRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var result = await service.CreateWorkspaceAsync(
            userId,
            request?.Name,
            cancellationToken);
        if (!result.IsSuccess || result.Workspace is null)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            userId,
            AuditActions.WorkspaceCreated,
            httpContext,
            entityType: "workspace",
            entityId: result.Workspace.Id.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: result.Workspace.Id,
            workspaceName: result.Workspace.Name);
        return Results.Created(
            $"/api/v1/workspaces/{result.Workspace.Id}",
            ToResponse(result.Workspace, WorkspaceRole.Owner));
    }

    private static async Task<IResult> GetAsync(
        Guid workspaceId,
        ClaimsPrincipal principal,
        WorkspaceService service,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var access = await service.GetAccessAsync(workspaceId, userId, cancellationToken);
        return access is null ? NotFound() : Results.Ok(ToResponse(access.Workspace, access.Role));
    }

    private static async Task<IResult> RenameAsync(
        Guid workspaceId,
        RenameWorkspaceRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var result = await service.RenameAsync(
            workspaceId,
            userId,
            request?.Name,
            cancellationToken);
        if (!result.IsSuccess || result.Workspace is null)
        {
            return MapResult(result);
        }

        var access = await service.GetAccessAsync(workspaceId, userId, cancellationToken);
        if (access is null)
        {
            return NotFound();
        }

        await auditLogger.RecordAsync(
            userId,
            AuditActions.WorkspaceRenamed,
            httpContext,
            entityType: "workspace",
            entityId: workspaceId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace.Name);
        return Results.Ok(ToResponse(result.Workspace, access.Role));
    }

    private static async Task<IResult> DeleteAsync(
        Guid workspaceId,
        [FromBody] DeleteWorkspaceRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var result = await service.DeleteWorkspaceAsync(
            workspaceId,
            userId,
            request?.Confirmation,
            cancellationToken);
        if (!result.IsSuccess || result.Workspace is null)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            userId,
            AuditActions.WorkspaceDeleted,
            httpContext,
            entityType: "workspace",
            entityId: workspaceId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace.Name);
        return Results.StatusCode(StatusCodes.Status202Accepted);
    }

    private static async Task<IResult> ListMembersAsync(
        Guid workspaceId,
        ClaimsPrincipal principal,
        WorkspaceService service,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var members = await service.ListMembersAsync(workspaceId, userId, cancellationToken);
        if (members is null)
        {
            return NotFound();
        }

        return Results.Ok(members
            .Select(member => new WorkspaceMemberResponse(
                member.UserId,
                member.Username,
                WorkspaceRoles.ToDbString(member.Role),
                member.IsActive,
                member.JoinedAt))
            .ToList());
    }

    private static async Task<IResult> AddMemberAsync(
        Guid workspaceId,
        AddWorkspaceMemberRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var result = await service.AddMemberAsync(
            workspaceId,
            userId,
            request?.Username,
            request?.Role,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            userId,
            AuditActions.WorkspaceMemberAdded,
            httpContext,
            entityType: "workspace",
            entityId: workspaceId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace?.Name);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangeMemberRoleAsync(
        Guid workspaceId,
        Guid userId,
        ChangeWorkspaceMemberRoleRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await service.ChangeRoleAsync(
            workspaceId,
            actorUserId,
            userId,
            request?.Role,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            actorUserId,
            AuditActions.WorkspaceMemberRoleChanged,
            httpContext,
            entityType: "workspace_member",
            entityId: userId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace?.Name);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveMemberAsync(
        Guid workspaceId,
        Guid userId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var actorUserId))
        {
            return Unauthorized();
        }

        var result = await service.RemoveMemberAsync(
            workspaceId,
            actorUserId,
            userId,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            actorUserId,
            AuditActions.WorkspaceMemberRemoved,
            httpContext,
            entityType: "workspace_member",
            entityId: userId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace?.Name);
        return Results.NoContent();
    }

    private static async Task<IResult> LeaveAsync(
        Guid workspaceId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var userId))
        {
            return Unauthorized();
        }

        var result = await service.LeaveAsync(workspaceId, userId, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            userId,
            AuditActions.WorkspaceLeft,
            httpContext,
            entityType: "workspace",
            entityId: workspaceId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace?.Name);
        return Results.NoContent();
    }

    private static async Task<IResult> TransferOwnershipAsync(
        Guid workspaceId,
        TransferWorkspaceOwnershipRequest? request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceService service,
        AuditLogger auditLogger,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(principal, out var actorUserId))
        {
            return Unauthorized();
        }

        if (request is null || request.UserId == Guid.Empty)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Не указан пользователь");
        }

        var result = await service.TransferOwnershipAsync(
            workspaceId,
            actorUserId,
            request.UserId,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        await auditLogger.RecordAsync(
            actorUserId,
            AuditActions.WorkspaceOwnershipTransferred,
            httpContext,
            entityType: "workspace",
            entityId: request.UserId.ToString(),
            cancellationToken: cancellationToken,
            workspaceId: workspaceId,
            workspaceName: result.Workspace?.Name);
        return Results.NoContent();
    }

    private static WorkspaceResponse ToResponse(Workspace workspace, WorkspaceRole role)
        => new(
            workspace.Id,
            workspace.Name,
            WorkspaceRoles.ToDbString(role),
            workspace.CreatedAt,
            workspace.UpdatedAt);

    private static IResult MapResult(WorkspaceOperationResult result)
        => result.Status switch
        {
            WorkspaceOperationStatus.Invalid => Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Некорректный запрос",
                detail: result.Error),
            WorkspaceOperationStatus.NotFound => Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Не найдено",
                detail: result.Error),
            WorkspaceOperationStatus.Forbidden => Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Доступ запрещён",
                detail: result.Error),
            WorkspaceOperationStatus.Conflict => Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Конфликт",
                detail: result.Error),
            _ => Results.NoContent(),
        };

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        var subject = principal.FindFirst(JwtClaimNames.Subject)?.Value;
        return Guid.TryParse(subject, out userId) && userId != Guid.Empty;
    }

    private static IResult Unauthorized()
        => Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Некорректный токен");

    private static IResult NotFound()
        => Results.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Не найдено");
}
