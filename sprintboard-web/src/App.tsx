import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type User = { id: string; email: string }
type Project = { id: string; name: string; description: string | null; createdAt: string; updatedAt: string }
type TaskStatus = 'todo' | 'inProgress' | 'done'
type TaskPriority = 'low' | 'medium' | 'high'
type ProjectTask = {
  id: string
  projectId: string
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  dueDate: string | null
  createdAt: string
  updatedAt: string
}
type AuthMode = 'login' | 'register'
type ProjectFormMode = 'create' | 'edit'

const emptyProjectDraft = { name: '', description: '' }
const emptyTaskDraft = { title: '', description: '', status: 'todo' as TaskStatus, priority: 'medium' as TaskPriority, dueDate: '' }

const requestAntiforgeryToken = async () => {
  const response = await fetch('/api/auth/antiforgery', { credentials: 'include' })
  if (!response.ok) throw new Error('The API could not issue an antiforgery token.')
  const body = await response.json() as { requestToken?: string }
  if (!body.requestToken) throw new Error('The API returned an empty antiforgery token.')
  return body.requestToken
}

const errorMessage = async (response: Response) => {
  const body = await response.json().catch(() => null) as
    | { error?: string; title?: string; detail?: string; errors?: Record<string, string[]> }
    | null

  if (body?.errors) return Object.values(body.errors).flat().join(' ')
  return body?.error ?? body?.detail ?? body?.title ?? `Request failed (${response.status}).`
}

const apiRequest = async <T,>(path: string, token: string, init: RequestInit = {}): Promise<T> => {
  const method = (init.method ?? 'GET').toUpperCase()
  const headers = new Headers(init.headers)
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  if (method !== 'GET' && method !== 'HEAD') headers.set('X-CSRF-TOKEN', token)

  const response = await fetch(path, { ...init, headers, credentials: 'include' })
  if (!response.ok) throw new Error(await errorMessage(response))
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

const statusLabel = (status: TaskStatus) => ({ todo: 'To do', inProgress: 'In progress', done: 'Done' })[status]
const formatDate = (value: string) => new Date(value).toLocaleDateString('en-GB')
const compareTasks = (left: ProjectTask, right: ProjectTask) =>
  (left.dueDate ?? '9999-12-31').localeCompare(right.dueDate ?? '9999-12-31') || left.title.localeCompare(right.title)
const allowedNextStatuses = (status: TaskStatus): TaskStatus[] => {
  if (status === 'todo') return ['todo', 'inProgress']
  if (status === 'inProgress') return ['todo', 'inProgress', 'done']
  return ['inProgress', 'done']
}

export default function App() {
  const [user, setUser] = useState<User | null>(null)
  const [projects, setProjects] = useState<Project[]>([])
  const [selectedProjectId, setSelectedProjectId] = useState('')
  const [tasks, setTasks] = useState<ProjectTask[]>([])
  const [antiforgeryToken, setAntiforgeryToken] = useState('')
  const [mode, setMode] = useState<AuthMode>('login')
  const [loading, setLoading] = useState(true)
  const [loadingProjects, setLoadingProjects] = useState(false)
  const [loadingTasks, setLoadingTasks] = useState(false)
  const [taskReloadKey, setTaskReloadKey] = useState(0)
  const [statusFilter, setStatusFilter] = useState<TaskStatus | 'all'>('all')
  const [priorityFilter, setPriorityFilter] = useState<TaskPriority | 'all'>('all')
  const [updatingTaskId, setUpdatingTaskId] = useState<string | null>(null)
  const [working, setWorking] = useState(false)
  const [projectFormMode, setProjectFormMode] = useState<ProjectFormMode | null>(null)
  const [projectDraft, setProjectDraft] = useState(emptyProjectDraft)
  const [taskFormOpen, setTaskFormOpen] = useState(false)
  const [editingTaskId, setEditingTaskId] = useState<string | null>(null)
  const [taskDraft, setTaskDraft] = useState(emptyTaskDraft)
  const [message, setMessage] = useState('')
  const [messageKind, setMessageKind] = useState<'success' | 'error'>('success')
  const [taskLoadError, setTaskLoadError] = useState('')

  const selectedProject = projects.find(project => project.id === selectedProjectId) ?? null

  const loadProjects = async () => {
    setLoadingProjects(true)
    try {
      const nextProjects = await apiRequest<Project[]>('/api/projects', antiforgeryToken)
      setProjects(nextProjects)
      setSelectedProjectId(current => nextProjects.some(project => project.id === current)
        ? current
        : nextProjects[0]?.id ?? '')
    } finally {
      setLoadingProjects(false)
    }
  }

  useEffect(() => {
    let active = true
    const initialize = async () => {
      try {
        const token = await requestAntiforgeryToken()
        if (!active) return
        setAntiforgeryToken(token)

        const response = await fetch('/api/auth/me', { credentials: 'include' })
        if (response.ok) {
          const signedInUser = await response.json() as User
          if (!active) return
          setUser(signedInUser)
          const nextProjects = await apiRequest<Project[]>('/api/projects', token)
          if (!active) return
          setProjects(nextProjects)
          setSelectedProjectId(nextProjects[0]?.id ?? '')
        } else if (response.status !== 401) {
          throw new Error(await errorMessage(response))
        }
      } catch (error) {
        if (active) {
          setMessageKind('error')
          setMessage(error instanceof Error ? error.message : 'The application could not start.')
        }
      } finally {
        if (active) setLoading(false)
      }
    }

    void initialize()
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!user || !selectedProjectId) {
      setTasks([])
      setTaskLoadError('')
      return
    }

    let active = true
    setLoadingTasks(true)
    setTaskLoadError('')
    void apiRequest<ProjectTask[]>(`/api/projects/${selectedProjectId}/tasks`, antiforgeryToken)
      .then(nextTasks => { if (active) setTasks(nextTasks) })
      .catch(error => {
        if (active) setTaskLoadError(error instanceof Error ? error.message : 'Tasks could not be loaded.')
      })
      .finally(() => { if (active) setLoadingTasks(false) })

    return () => { active = false }
  }, [user, selectedProjectId, antiforgeryToken, taskReloadKey])

  const showSuccess = (text: string) => {
    setMessageKind('success')
    setMessage(text)
  }

  const showError = (error: unknown, fallback: string) => {
    setMessageKind('error')
    setMessage(error instanceof Error ? error.message : fallback)
  }

  const submitAuthentication = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setMessage('')
    setWorking(true)
    const formElement = event.currentTarget
    const form = new FormData(formElement)
    const payload = { email: String(form.get('email') ?? ''), password: String(form.get('password') ?? '') }

    try {
      const signedInUser = await apiRequest<User>(`/api/auth/${mode}`, antiforgeryToken, {
        method: 'POST',
        body: JSON.stringify(payload),
      })
      setUser(signedInUser)
      setAntiforgeryToken(await requestAntiforgeryToken())
      await loadProjects()
      formElement.reset()
    } catch (error) {
      showError(error, 'Authentication failed.')
    } finally {
      setWorking(false)
    }
  }

  const startCreateProject = () => {
    setProjectDraft(emptyProjectDraft)
    setProjectFormMode('create')
    setMessage('')
  }

  const startEditProject = () => {
    if (!selectedProject) return
    setProjectDraft({ name: selectedProject.name, description: selectedProject.description ?? '' })
    setProjectFormMode('edit')
    setMessage('')
  }

  const cancelProjectForm = () => {
    setProjectFormMode(null)
    setProjectDraft(emptyProjectDraft)
  }

  const submitProject = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!projectDraft.name.trim()) {
      showError(new Error('Project name cannot be blank.'), 'The project could not be saved.')
      return
    }
    setMessage('')
    setWorking(true)
    const payload = { name: projectDraft.name.trim(), description: projectDraft.description }

    try {
      if (projectFormMode === 'edit' && selectedProject) {
        const updatedProject = await apiRequest<Project>(`/api/projects/${selectedProject.id}`, antiforgeryToken, {
          method: 'PUT', body: JSON.stringify(payload),
        })
        setProjects(current => current.map(project => project.id === updatedProject.id ? updatedProject : project)
          .sort((left, right) => left.name.localeCompare(right.name)))
        showSuccess('Project updated.')
      } else {
        const createdProject = await apiRequest<Project>('/api/projects', antiforgeryToken, {
          method: 'POST', body: JSON.stringify(payload),
        })
        setProjects(current => [...current, createdProject].sort((left, right) => left.name.localeCompare(right.name)))
        setSelectedProjectId(createdProject.id)
        showSuccess('Project created.')
      }
      cancelProjectForm()
    } catch (error) {
      showError(error, 'The project could not be saved.')
    } finally {
      setWorking(false)
    }
  }

  const startCreateTask = () => {
    setTaskDraft(emptyTaskDraft)
    setEditingTaskId(null)
    setTaskFormOpen(true)
    setMessage('')
  }

  const startEditTask = (task: ProjectTask) => {
    setTaskDraft({
      title: task.title,
      description: task.description ?? '',
      status: task.status,
      priority: task.priority,
      dueDate: task.dueDate ?? '',
    })
    setEditingTaskId(task.id)
    setTaskFormOpen(true)
    setMessage('')
  }

  const cancelTaskForm = () => {
    setTaskFormOpen(false)
    setEditingTaskId(null)
    setTaskDraft(emptyTaskDraft)
  }

  const submitTask = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!selectedProject) return
    if (!taskDraft.title.trim()) {
      showError(new Error('Task title cannot be blank.'), 'The task could not be saved.')
      return
    }
    setMessage('')
    setWorking(true)
    const payload = {
      title: taskDraft.title.trim(),
      description: taskDraft.description,
      priority: taskDraft.priority,
      dueDate: taskDraft.dueDate || null,
      ...(editingTaskId ? { status: taskDraft.status } : {}),
    }
    const url = `/api/projects/${selectedProject.id}/tasks${editingTaskId ? `/${editingTaskId}` : ''}`

    try {
      const savedTask = await apiRequest<ProjectTask>(url, antiforgeryToken, {
        method: editingTaskId ? 'PUT' : 'POST', body: JSON.stringify(payload),
      })
      setTasks(current => editingTaskId
        ? current.map(task => task.id === savedTask.id ? savedTask : task).sort(compareTasks)
        : [...current, savedTask].sort(compareTasks))
      showSuccess(editingTaskId ? 'Task updated.' : 'Task created.')
      cancelTaskForm()
    } catch (error) {
      showError(error, 'The task could not be saved.')
    } finally {
      setWorking(false)
    }
  }

  const updateTaskField = async (task: ProjectTask, changes: Partial<Pick<ProjectTask, 'status' | 'priority'>>) => {
    if (!selectedProject || updatingTaskId) return
    const nextStatus = changes.status ?? task.status
    if (!allowedNextStatuses(task.status).includes(nextStatus)) {
      showError(new Error('That status change is not allowed.'), 'The task could not be updated.')
      return
    }

    setUpdatingTaskId(task.id)
    setMessage('')
    try {
      const savedTask = await apiRequest<ProjectTask>(`/api/projects/${selectedProject.id}/tasks/${task.id}`, antiforgeryToken, {
        method: 'PUT',
        body: JSON.stringify({
          title: task.title,
          description: task.description,
          status: nextStatus,
          priority: changes.priority ?? task.priority,
          dueDate: task.dueDate,
        }),
      })
      setTasks(current => current.map(currentTask => currentTask.id === savedTask.id ? savedTask : currentTask).sort(compareTasks))
      showSuccess('Task updated.')
    } catch (error) {
      showError(error, 'The task could not be updated.')
    } finally {
      setUpdatingTaskId(null)
    }
  }

  const visibleTasks = tasks.filter(task =>
    (statusFilter === 'all' || task.status === statusFilter) &&
    (priorityFilter === 'all' || task.priority === priorityFilter))

  const signOut = async () => {
    setMessage('')
    setWorking(true)
    try {
      await apiRequest<void>('/api/auth/logout', antiforgeryToken, { method: 'POST' })
      setUser(null)
      setProjects([])
      setSelectedProjectId('')
      setTasks([])
      cancelProjectForm()
      cancelTaskForm()
      setAntiforgeryToken(await requestAntiforgeryToken())
    } catch (error) {
      showError(error, 'Sign out failed.')
    } finally {
      setWorking(false)
    }
  }

  if (loading) return <main className="loading-state">Connecting to SprintBoard…</main>

  return (
    <main className="app-shell">
      <header className="topbar">
        <a className="brand" href="/" aria-label="SprintBoard home">
          <span className="brand-mark">S</span><span>SprintBoard</span>
        </a>
        {user && (
          <div className="account-bar">
            <span>{user.email}</span>
            <button className="button button-quiet" onClick={signOut} disabled={working}>Sign out</button>
          </div>
        )}
      </header>

      {message && <div className={`notice notice-${messageKind}`} role={messageKind === 'error' ? 'alert' : 'status'}>{message}</div>}

      {!user ? (
        <section className="auth-layout">
          <div className="intro-panel">
            <p className="eyebrow">A clearer way to move work forward</p>
            <h1>Make good work easier to see.</h1>
            <p className="intro-copy">Keep projects together, give each next step a home, and make progress visible to your team.</p>
            <div className="intro-stats"><span>Projects</span><span>Tasks</span><span>Momentum</span></div>
          </div>

          <section className="auth-card" aria-labelledby="auth-title">
            <div className="tab-row" role="tablist" aria-label="Account access">
              <button className={mode === 'login' ? 'tab active' : 'tab'} onClick={() => setMode('login')} role="tab" aria-selected={mode === 'login'}>Sign in</button>
              <button className={mode === 'register' ? 'tab active' : 'tab'} onClick={() => setMode('register')} role="tab" aria-selected={mode === 'register'}>Create account</button>
            </div>
            <h2 id="auth-title">{mode === 'login' ? 'Welcome back' : 'Start your workspace'}</h2>
            <p className="muted">{mode === 'login' ? 'Sign in to see your projects.' : 'Create an account to start organising your work.'}</p>
            <form onSubmit={submitAuthentication} className="form-stack">
              <label>Email address<input name="email" type="email" autoComplete="email" required maxLength={254} /></label>
              <label>Password<input name="password" type="password" autoComplete={mode === 'login' ? 'current-password' : 'new-password'} required minLength={mode === 'login' ? 1 : 12} maxLength={128} /></label>
              {mode === 'register' && <p className="field-hint">Use at least 12 characters, including uppercase, lowercase, a number, and a symbol.</p>}
              <button className="button button-primary button-wide" type="submit" disabled={working || !antiforgeryToken}>
                {working ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create account'}
              </button>
            </form>
          </section>
        </section>
      ) : (
        <section className="workspace">
          <div className="workspace-heading">
            <div><p className="eyebrow">Your workspace</p><h1>Projects</h1><p className="muted">A focused place for the work you own.</p></div>
            <div className="workspace-actions">
              <span className="count-pill">{projects.length} {projects.length === 1 ? 'project' : 'projects'}</span>
              <button className="button button-primary" onClick={startCreateProject}>New project</button>
            </div>
          </div>

          <div className="workspace-grid">
            <section className="project-list-panel" aria-label="Your projects">
              <div className="section-heading"><div><h2>Your projects</h2><p className="muted">Select a project to see its tasks.</p></div></div>
              {loadingProjects ? <div className="inline-loading">Loading projects…</div> : projects.length === 0 ? (
                <div className="empty-state"><span className="empty-icon">＋</span><h2>Your first project starts here</h2><p>Create a project to give a goal and its tasks a shared home.</p></div>
              ) : (
                <div className="project-list">
                  {projects.map(project => (
                    <div className={project.id === selectedProjectId ? 'project-row selected' : 'project-row'} key={project.id}>
                      <button className="project-select" onClick={() => { setSelectedProjectId(project.id); setStatusFilter('all'); setPriorityFilter('all'); cancelTaskForm() }} aria-pressed={project.id === selectedProjectId}>
                        <span className="project-card-icon">{project.name.slice(0, 1).toUpperCase()}</span>
                        <span className="project-summary"><strong>{project.name}</strong><span>{project.description || 'No description yet.'}</span></span>
                        <time dateTime={project.updatedAt}>Updated {formatDate(project.updatedAt)}</time>
                      </button>
                      {project.id === selectedProjectId && <span className="selected-marker" aria-label="Selected project">Selected</span>}
                    </div>
                  ))}
                </div>
              )}
            </section>

            <section className="project-form-card" aria-label="Project details">
              {projectFormMode ? (
                <>
                  <p className="eyebrow">{projectFormMode === 'edit' ? 'Project settings' : 'Get started'}</p>
                  <h2>{projectFormMode === 'edit' ? 'Edit project' : 'Create a project'}</h2>
                  <p className="muted">{projectFormMode === 'edit' ? 'Update the name or description for this project.' : 'Give a goal and its tasks a shared home.'}</p>
                  <form onSubmit={submitProject} className="form-stack">
                    <label>Project name<input value={projectDraft.name} onChange={event => setProjectDraft(current => ({ ...current, name: event.target.value }))} required minLength={1} maxLength={120} placeholder="e.g. Website refresh" /></label>
                    <label>Description <span className="optional">Optional</span><textarea value={projectDraft.description} onChange={event => setProjectDraft(current => ({ ...current, description: event.target.value }))} rows={4} maxLength={2000} placeholder="What are you working towards?" /></label>
                    <div className="form-actions">
                      <button className="button button-primary" type="submit" disabled={working || !antiforgeryToken}>{working ? 'Saving…' : 'Save project'}</button>
                      <button className="button button-quiet" type="button" onClick={cancelProjectForm} disabled={working}>Cancel</button>
                    </div>
                  </form>
                </>
              ) : selectedProject ? (
                <>
                  <p className="eyebrow">Selected project</p>
                  <h2>{selectedProject.name}</h2>
                  <p className="project-description">{selectedProject.description || 'No description yet.'}</p>
                  <dl className="project-meta"><div><dt>Created</dt><dd>{formatDate(selectedProject.createdAt)}</dd></div><div><dt>Last updated</dt><dd>{formatDate(selectedProject.updatedAt)}</dd></div></dl>
                  <button className="button button-quiet" onClick={startEditProject}>Edit project</button>
                </>
              ) : (
                <div className="project-prompt"><span className="empty-icon">✦</span><h2>Start with a project</h2><p className="muted">Create a project, then add tasks and keep their progress together.</p><button className="button button-primary" onClick={startCreateProject}>Create project</button></div>
              )}
            </section>
          </div>

          {selectedProject && (
            <section className="tasks-section" aria-labelledby="tasks-heading">
              <div className="tasks-heading">
                <div><p className="eyebrow">Project work</p><h2 id="tasks-heading">Tasks</h2><p className="muted">Tasks saved in <strong>{selectedProject.name}</strong> stay here when you return.</p></div>
                <button className="button button-primary" onClick={startCreateTask}>New task</button>
              </div>
              <div className="task-workspace">
                <div className="task-list-panel" aria-label="Project tasks">
                  {loadingTasks ? <div className="inline-loading">Loading tasks…</div> : taskLoadError ? (
                    <div className="empty-state error-state"><h3>Tasks could not be loaded</h3><p>{taskLoadError}</p><button className="button button-quiet" onClick={() => setTaskReloadKey(current => current + 1)}>Try again</button></div>
                  ) : tasks.length === 0 ? (
                    <div className="empty-state"><span className="empty-icon">✓</span><h3>No tasks yet</h3><p>Add the next action for this project. You can edit it later.</p><button className="button button-quiet" onClick={startCreateTask}>Create the first task</button></div>
                  ) : (
                    <>
                      <div className="board-toolbar" aria-label="Task filters">
                        <label>Status filter
                          <select value={statusFilter} onChange={event => setStatusFilter(event.target.value as TaskStatus | 'all')}>
                            <option value="all">All statuses</option>
                            <option value="todo">To do</option>
                            <option value="inProgress">In progress</option>
                            <option value="done">Done</option>
                          </select>
                        </label>
                        <label>Priority filter
                          <select value={priorityFilter} onChange={event => setPriorityFilter(event.target.value as TaskPriority | 'all')}>
                            <option value="all">All priorities</option>
                            <option value="low">Low</option>
                            <option value="medium">Medium</option>
                            <option value="high">High</option>
                          </select>
                        </label>
                        <span className="board-result-count" aria-live="polite">{visibleTasks.length} of {tasks.length} tasks</span>
                      </div>
                      {visibleTasks.length === 0 ? (
                        <div className="empty-state board-empty"><h3>No tasks match these filters</h3><p>Change or clear the status and priority filters to see more tasks.</p></div>
                      ) : (
                        <div className="kanban-board" aria-label="Tasks by status">
                          {(['todo', 'inProgress', 'done'] as const).map(status => {
                            const columnTasks = visibleTasks.filter(task => task.status === status)
                            return (
                              <section className="kanban-column" key={status} aria-labelledby={`column-${status}`}>
                                <div className="kanban-column-heading"><h3 id={`column-${status}`}>{statusLabel(status)}</h3><span className="count-pill">{columnTasks.length}</span></div>
                                <div className="kanban-column-content">
                                  {columnTasks.length === 0 ? <p className="column-empty">No tasks in this state.</p> : columnTasks.map(task => (
                                    <article className="task-card" key={task.id}>
                                      <div className="task-card-top"><span className={`status-pill status-${task.status}`}>{statusLabel(task.status)}</span><button className="button button-quiet button-small" onClick={() => startEditTask(task)}>Edit</button></div>
                                      <h4>{task.title}</h4>
                                      {task.description && <p className="task-description">{task.description}</p>}
                                      <div className="task-card-controls">
                                        <label>Status
                                          <select aria-label={`Status for ${task.title}`} value={task.status} disabled={updatingTaskId !== null} onChange={event => void updateTaskField(task, { status: event.target.value as TaskStatus })}>
                                            {allowedNextStatuses(task.status).map(nextStatus => <option value={nextStatus} key={nextStatus}>{statusLabel(nextStatus)}</option>)}
                                          </select>
                                        </label>
                                        <label>Priority
                                          <select aria-label={`Priority for ${task.title}`} value={task.priority} disabled={updatingTaskId !== null} onChange={event => void updateTaskField(task, { priority: event.target.value as TaskPriority })}>
                                            <option value="low">Low</option><option value="medium">Medium</option><option value="high">High</option>
                                          </select>
                                        </label>
                                      </div>
                                      <div className="task-card-meta"><span>Updated {formatDate(task.updatedAt)}</span>{task.dueDate && <span>Due {formatDate(task.dueDate + 'T00:00:00')}</span>}</div>
                                    </article>
                                  ))}
                                </div>
                              </section>
                            )
                          })}
                        </div>
                      )}
                    </>
                  )}
                </div>

                <section className="task-form-card" aria-label={editingTaskId ? 'Edit task' : 'Create task'}>
                  {taskFormOpen ? (
                    <>
                      <p className="eyebrow">{editingTaskId ? 'Update your work' : 'Add to this project'}</p>
                      <h3>{editingTaskId ? 'Edit task' : 'Create a task'}</h3>
                      <form onSubmit={submitTask} className="form-stack">
                        <label>Task title<input value={taskDraft.title} onChange={event => setTaskDraft(current => ({ ...current, title: event.target.value }))} required minLength={1} maxLength={160} placeholder="e.g. Prepare the first draft" /></label>
                        <label>Description <span className="optional">Optional</span><textarea value={taskDraft.description} onChange={event => setTaskDraft(current => ({ ...current, description: event.target.value }))} rows={3} maxLength={2000} placeholder="Add a little more context" /></label>
                        <div className="form-row">
                          <label>Priority<select value={taskDraft.priority} onChange={event => setTaskDraft(current => ({ ...current, priority: event.target.value as TaskPriority }))}><option value="low">Low</option><option value="medium">Medium</option><option value="high">High</option></select></label>
                          <label>Due date<input type="date" value={taskDraft.dueDate} onChange={event => setTaskDraft(current => ({ ...current, dueDate: event.target.value }))} /></label>
                        </div>
                        {editingTaskId ? (
                          <label>Status<select value={taskDraft.status} onChange={event => setTaskDraft(current => ({ ...current, status: event.target.value as TaskStatus }))}>
                            {allowedNextStatuses(tasks.find(task => task.id === editingTaskId)?.status ?? taskDraft.status).map(status => <option value={status} key={status}>{statusLabel(status)}</option>)}
                          </select></label>
                        ) : <p className="field-hint">New tasks start as To do. You can move them forward when you edit them.</p>}
                        <div className="form-actions">
                          <button className="button button-primary" type="submit" disabled={working || !antiforgeryToken}>{working ? 'Saving…' : editingTaskId ? 'Save task' : 'Create task'}</button>
                          <button className="button button-quiet" type="button" onClick={cancelTaskForm} disabled={working}>Cancel</button>
                        </div>
                      </form>
                    </>
                  ) : (
                    <div className="task-form-prompt"><span className="empty-icon">＋</span><h3>Keep work moving</h3><p className="muted">Create a task for this project, or select Edit on an existing task.</p><button className="button button-quiet" onClick={startCreateTask}>Add a task</button></div>
                  )}
                </section>
              </div>
            </section>
          )}
        </section>
      )}

      <footer className="footer"><span>SprintBoard</span><span>Small steps. Shared progress.</span></footer>
    </main>
  )
}
