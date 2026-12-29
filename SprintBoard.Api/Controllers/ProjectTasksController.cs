using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SprintBoard.Api.Data;
using SprintBoard.Api.Models;

namespace SprintBoard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/projects/{projectId:guid}/tasks")]
public sealed class ProjectTasksController(
    ApplicationDbContext dbContext,
    UserManager<AppUser> userManager) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("List tasks in an owned project")]
    [ProducesResponseType(typeof(IReadOnlyList<ProjectTaskResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProjectTaskResponse>>> GetTasks(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var ownsProject = await dbContext.Projects.AnyAsync(
            project => project.Id == projectId && project.OwnerId == ownerId,
            cancellationToken);

        if (!ownsProject)
        {
            return ProjectOrTaskNotFoundProblem();
        }

        var tasks = await dbContext.ProjectTasks
            .AsNoTracking()
            .Where(task => task.ProjectId == projectId)
            .OrderBy(task => task.DueDate)
            .ThenBy(task => task.Title)
            .Select(task => new ProjectTaskResponse(
                task.Id,
                task.ProjectId,
                task.Title,
                task.Description,
                task.Status,
                task.Priority,
                task.DueDate,
                task.CreatedAt,
                task.UpdatedAt))
            .ToListAsync(cancellationToken);

        return Ok(tasks);
    }

    [HttpGet("{taskId:guid}")]
    [EndpointSummary("Get a task in an owned project")]
    [ProducesResponseType(typeof(ProjectTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectTaskResponse>> GetTask(
        Guid projectId,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var task = await dbContext.ProjectTasks
            .AsNoTracking()
            .Where(item => item.Id == taskId && item.ProjectId == projectId && item.Project.OwnerId == ownerId)
            .Select(item => new ProjectTaskResponse(
                item.Id,
                item.ProjectId,
                item.Title,
                item.Description,
                item.Status,
                item.Priority,
                item.DueDate,
                item.CreatedAt,
                item.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return task is null ? ProjectOrTaskNotFoundProblem() : Ok(task);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Create a task in an owned project")]
    [EndpointDescription("New tasks start in Todo. Send an antiforgery token.")]
    [ProducesResponseType(typeof(ProjectTaskResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectTaskResponse>> CreateTask(
        Guid projectId,
        CreateProjectTaskRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var ownsProject = await dbContext.Projects.AnyAsync(
            project => project.Id == projectId && project.OwnerId == ownerId,
            cancellationToken);

        if (!ownsProject)
        {
            return ProjectOrTaskNotFoundProblem();
        }

        var now = DateTimeOffset.UtcNow;
        var task = new ProjectTask
        {
            ProjectId = projectId,
            Title = request.Title.Trim(),
            Description = NormalizeDescription(request.Description),
            Priority = request.Priority!.Value,
            DueDate = request.DueDate,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.ProjectTasks.Add(task);
        await dbContext.SaveChangesAsync(cancellationToken);

        var response = ToResponse(task);
        return CreatedAtAction(nameof(GetTask), new { projectId, taskId = task.Id }, response);
    }

    [HttpPut("{taskId:guid}")]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Update a task in an owned project")]
    [EndpointDescription("Allowed transitions are Todo to InProgress, InProgress to Todo or Done, and Done to InProgress. Keeping the current status is allowed.")]
    [ProducesResponseType(typeof(ProjectTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectTaskResponse>> UpdateTask(
        Guid projectId,
        Guid taskId,
        UpdateProjectTaskRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var task = await dbContext.ProjectTasks.SingleOrDefaultAsync(
            item => item.Id == taskId && item.ProjectId == projectId && item.Project.OwnerId == ownerId,
            cancellationToken);

        if (task is null)
        {
            return ProjectOrTaskNotFoundProblem();
        }

        var nextStatus = request.Status!.Value;
        if (!task.TryTransitionTo(nextStatus))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid task status transition",
                detail: "The task cannot move to the requested status from its current status.");
        }

        task.Title = request.Title.Trim();
        task.Description = NormalizeDescription(request.Description);
        task.Priority = request.Priority!.Value;
        task.DueDate = request.DueDate;
        var now = DateTimeOffset.UtcNow;
        task.UpdatedAt = now > task.UpdatedAt ? now : task.UpdatedAt.AddTicks(1);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(task));
    }

    [HttpDelete("{taskId:guid}")]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Delete a task in an owned project")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTask(
        Guid projectId,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var task = await dbContext.ProjectTasks.SingleOrDefaultAsync(
            item => item.Id == taskId && item.ProjectId == projectId && item.Project.OwnerId == ownerId,
            cancellationToken);

        if (task is null)
        {
            return ProjectOrTaskNotFoundProblem();
        }

        dbContext.ProjectTasks.Remove(task);
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private Guid GetOwnerId() => Guid.Parse(userManager.GetUserId(User)!);

    private ObjectResult ProjectOrTaskNotFoundProblem() => Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Project or task not found",
        detail: "The project or task was not found or is not accessible.");

    private static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private static ProjectTaskResponse ToResponse(ProjectTask task) =>
        new(
            task.Id,
            task.ProjectId,
            task.Title,
            task.Description,
            task.Status,
            task.Priority,
            task.DueDate,
            task.CreatedAt,
            task.UpdatedAt);
}

public sealed record CreateProjectTaskRequest(
    [Required, RegularExpression(@".*\S.*"), StringLength(160, MinimumLength = 1)] string Title,
    [StringLength(2_000)] string? Description,
    [Required] TaskPriority? Priority,
    DateOnly? DueDate);

public sealed record UpdateProjectTaskRequest(
    [Required, RegularExpression(@".*\S.*"), StringLength(160, MinimumLength = 1)] string Title,
    [StringLength(2_000)] string? Description,
    [Required] ProjectTaskStatus? Status,
    [Required] TaskPriority? Priority,
    DateOnly? DueDate);

public sealed record ProjectTaskResponse(
    Guid Id,
    Guid ProjectId,
    string Title,
    string? Description,
    ProjectTaskStatus Status,
    TaskPriority Priority,
    DateOnly? DueDate,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
