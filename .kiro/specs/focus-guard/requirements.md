# Requirements Document

## Introduction

FocusGuard is a Windows desktop application designed to combat time blindness during gaming and leisure screen sessions. The application provides a persistent background service that boots on Windows startup, maintains a daily task roster, and interrupts foreground applications at deterministic intervals with a mandatory, unclosable verification modal requiring progress self-reporting on active tasks.

Unlike passive reminders that are routinely dismissed or blocked by Windows Focus Assist and fullscreen graphics pipelines, FocusGuard enforces task accountability through an overlay window that resists standard dismissal commands and re-asserts focus above running games.

## Glossary

- **FocusGuard**: The Windows desktop application described in this specification
- **Background Service**: A Windows service that runs without user interaction and starts at boot time
- **Verification Modal**: An unclosable pop-up overlay window that requires user interaction
- **Task Roster**: A list of daily tasks maintained by the user within the application
- **Progress Self-Reporting**: The act of a user reporting their progress on active tasks
- **Time Blindness**: The phenomenon where users lose track of time during immersive activities
- **Focus Assist**: A Windows feature that suppresses notifications
- **Fullscreen Graphics Pipeline**: The rendering mode used by games and media applications

## Requirements

### Requirement 1: Windows Startup Integration

**User Story:** As a user, I want FocusGuard to start automatically when I log into Windows so that I don't have to remember to manually start the service each time.

#### Acceptance Criteria

1.1 WHEN the user installs FocusGuard, THE system SHALL register itself as a startup application using Windows boot mechanisms.

1.2 WHEN Windows completes user login, THE FocusGuard background service SHALL start automatically within 30 seconds.

1.3 WHEN the FocusGuard background service starts, THE system SHALL initialize the timing engine and task roster without requiring user intervention.

### Requirement 2: Background Timing Engine

**User Story:** As a user, I want FocusGuard to track time precisely in the background so that interruptions occur at consistent, predictable intervals.

#### Acceptance Criteria

2.1 THE system SHALL maintain a deterministic background timing engine with sub-second precision and low jitter.

2.2 WHILE the timing engine is active, THE system SHALL trigger interruption events at user-configurable intervals (default: 30 minutes).

2.3 WHILE the timing engine is active, THE system SHALL continue timing regardless of system sleep/hibernate state transitions.

2.4 THE timing engine SHALL operate with CPU utilization below 1% during idle periods.

### Requirement 3: Unclosable Verification Modal

**User Story:** As a user, I want to be forced to acknowledge my task progress so that I cannot simply dismiss reminders and continue gaming.

#### Acceptance Criteria

3.1 WHEN an interruption event triggers, THE system SHALL display a verification modal overlay that covers the entire screen.

3.2 THE verification modal SHALL resist standard window dismissal commands including Alt+F4, Escape key, and clicking outside the modal.

3.3 WHILE a fullscreen or borderless game is running, THE verification modal SHALL appear above the game window.

3.4 THE verification modal SHALL NOT be minimizable or movable by the user.

3.5 WHEN the user completes progress self-reporting on all active tasks, THE system SHALL dismiss the verification modal and allow the user to continue their previous activity.

### Requirement 4: Task Management System

**User Story:** As a user, I want to maintain a daily list of tasks so that I can report on my progress during interruption events.

#### Acceptance Criteria

4.1 THE system SHALL provide a task management interface for creating, editing, and deleting tasks.

4.2 WHEN the user creates a task, THE system SHALL store the task name, description, priority, and target completion time.

4.3 WHEN the user completes progress self-reporting, THE system SHALL record the task status (not started, in progress, completed) and any user-provided notes.

4.4 THE system SHALL persist tasks between application restarts using SQLite local storage.

4.5 WHEN a new day begins (midnight), THE system SHALL reset task progress status while preserving task definitions.

### Requirement 5: Data Persistence and Progress Tracking

**User Story:** As a user, I want my tasks and progress to be saved locally so that I can review my accountability history over time.

#### Acceptance Criteria

5.1 THE system SHALL use SQLite for all local data persistence.

5.2 THE system SHALL store a time-series record of all progress self-reporting events including timestamp, task status changes, and user notes.

5.3 WHEN the application experiences an unexpected shutdown, THE system SHALL recover all data from the last successful write operation.

5.4 THE system SHALL operate fully offline without requiring an internet connection for any core functionality.

### Requirement 6: Modular Architecture

**User Story:** As a developer, I want the codebase to be modular so that it can be generated and tested in stages using AI code generation tools.

#### Acceptance Criteria

6.1 THE system SHALL be organized into distinct modules with clear interfaces between components.

6.2 THE modules SHALL include: Startup Manager, Timing Engine, Overlay Manager, Task Manager, and Data Persistence Layer.

6.3 EACH module SHALL have a defined interface that allows for unit testing in isolation.

6.4 THE system SHALL support dependency injection for all cross-module communication.

### Requirement 7: Target Platform Support

**User Story:** As a user, I want FocusGuard to run on my Windows system so that it can interrupt my gaming sessions.

#### Acceptance Criteria

7.1 THE system SHALL target Windows 10 and Windows 11 operating systems with 64-bit architecture.

7.2 THE system SHALL NOT require administrative privileges for normal operation after initial installation.

7.3 THE system SHALL function correctly with Windows Focus Assist enabled.
