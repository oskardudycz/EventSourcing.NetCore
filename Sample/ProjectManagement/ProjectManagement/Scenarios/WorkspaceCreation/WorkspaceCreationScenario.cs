using ProjectManagement.Projects;
using ProjectManagement.Workspaces;

using static ProjectManagement.Projects.ProjectService;
using static ProjectManagement.Workspaces.WorkspaceService;

namespace ProjectManagement.Scenarios.WorkspaceCreation;

public static class WorkspaceCreationScenario
{
    public static (WorkspaceCreated, ProjectCreated) CreateWorkspace(
        Func<Guid> generateId,
        Guid userId,
        string name,
        string taskPrefix
    )
    {
        var workspaceId = generateId();
        var backlogId = generateId();

        return new(
            Handle(new CreateWorkspace(workspaceId, name, taskPrefix, userId)),
            Handle(new CreateBacklogProject(backlogId, workspaceId, userId))
        );
    }
}
