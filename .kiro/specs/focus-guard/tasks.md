# Implementation Plan

## Overview

This document outlines the implementation tasks for FocusGuard, a Windows desktop application that enforces task accountability during gaming sessions. The implementation follows a modular architecture with clear separation of concerns, allowing for staged development and testing.

## Tasks

### 1. Project Setup and Infrastructure

- [x] 1.1 Create .NET 8 WinForms solution and project structure
  - Create FocusGuard.sln solution file
  - Create FocusGuard.csproj with WinForms SDK references
  - Create FocusGuard.Tests.csproj with xUnit and Moq references
  - Configure NuGet packages: Dapper, System.Data.SQLite, Serilog
  - _Requirements: 6.1, 6.2_

- [x] 1.2 Set up dependency injection container
  - Add Microsoft.Extensions.DependencyInjection package
  - Create ServiceLocator class for DI container
  - Register all module interfaces and implementations
  - _Requirements: 6.4_

- [x] 1.3 Create base models and enums
  - Create TaskItem, ProgressRecord models
  - Create Priority, TaskStatus enums
  - Create AppConfiguration class
  - _Requirements: 4.2, 5.2_

### 2. Data Persistence Layer

- [x] 2.1 Implement SQLite database initialization
  - Create IDataPersistence interface
  - Implement SQLitePersistence class with connection management
  - Create database schema migration script
  - Enable WAL mode for crash recovery
  - _Requirements: 5.1, 5.3_

- [x] 2.2 Implement generic query and execute methods
  - Implement QueryAsync<T> for SELECT operations
  - Implement ExecuteAsync for INSERT/UPDATE/DELETE
  - Implement TransactionAsync for atomic operations
  - Add error handling and logging
  - _Requirements: 5.1_

- [x] 2.3 Write unit tests for Data Persistence Layer
  - Test CRUD operations with in-memory SQLite
  - Test transaction rollback on error
  - Test Property 7: CommittedData_SurvivesCrash
  - _Requirements: 5.3_

### 3. Task Manager Module

- [x] 3.1 Implement ITaskManager interface and TaskManager class
  - Implement GetTasksAsync for retrieving all tasks
  - Implement CreateTaskAsync with validation
  - Implement UpdateTaskAsync and DeleteTaskAsync
  - Add logging for all operations
  - _Requirements: 4.1, 4.2_

- [x] 3.2 Implement progress recording functionality
  - Implement RecordProgressAsync for status and notes
  - Store progress records with timestamps
  - Link progress records to tasks via foreign key
  - _Requirements: 4.3, 5.2_

- [x] 3.3 Implement daily progress reset
  - Create scheduled task to reset at midnight
  - Reset all task statuses to NotStarted
  - Preserve task definitions (name, description, priority)
  - _Requirements: 4.5_

- [x] 3.4 Write unit tests for Task Manager
  - Test Property 3: Task_RoundTrip_PreservesAllFields
  - Test Property 4: ProgressRecords_RetrievedInChronologicalOrder
  - Test Property 6: DailyReset_PreservesTaskDefinitions_ResetsProgress
  - _Requirements: 4.2, 4.4, 4.5, 5.2_

### 4. Timing Engine Module

- [x] 4.1 Implement ITimingEngine interface and TimingEngine class
  - Create timer with configurable interval
  - Implement Start/Stop methods
  - Raise InterruptionTriggered event on interval
  - _Requirements: 2.1, 2.2_

- [x] 4.2 Implement drift correction algorithm
  - Calculate drift on each tick
  - Adjust next interval to compensate
  - Track CurrentJitterMs property
  - _Requirements: 2.1_

- [x] 4.3 Implement power state transition handling
  - Subscribe to SystemEvents.PowerModeChanged
  - Store remaining time on suspend
  - Calculate elapsed time on resume
  - Trigger overdue interruptions after resume
  - _Requirements: 2.3_

- [x] 4.4 Write unit tests for Timing Engine
  - Test Property 1: Timing_Precision_WithinBounds
  - Test drift correction algorithm
  - Test power state handling with simulated events
  - _Requirements: 2.1, 2.2_

### 5. Overlay Manager Module

- [x] 5.1 Create VerificationModalForm WinForms form
  - Set form properties for fullscreen overlay
  - Create UI layout for task list display
  - Add progress reporting controls (status dropdown, notes textbox)
  - Style for readability and clarity
  - _Requirements: 3.1_

- [x] 5.2 Implement dismissal resistance
  - Override WndProc to ignore WM_CLOSE
  - Handle Alt+F4 and Escape key in KeyPreview
  - Remove minimize/maximize buttons and system menu
  - _Requirements: 3.2, 3.4_

- [x] 5.3 Implement fullscreen game overlay behavior
  - Import required Win32 API functions (SetForegroundWindow, SetWindowPos)
  - Set window to topmost z-order
  - Handle focus loss and re-assert focus
  - Test with common games (borderless and fullscreen)
  - _Requirements: 3.3_

- [x] 5.4 Implement IOverlayManager and OverlayManager class
  - Implement ShowAsync with task list parameter
  - Implement Hide method
  - Raise ProgressReportCompleted event
  - _Requirements: 3.1, 3.5_

- [x] 5.5 Write tests for Overlay Manager
  - Test Property 2: Modal_ResistsDismissal_Actions
  - Test Property 5: Modal_Dismissible_WhenAllTasksReported
  - Manual testing with actual games
  - _Requirements: 3.2, 3.4, 3.5_

### 6. Startup Manager Module

- [x] 6.1 Implement IStartupManager interface and StartupManager class
  - Implement RegisterStartupAsync using Registry
  - Implement UnregisterStartupAsync
  - Implement IsRegisteredForStartup property
  - Handle Registry access exceptions
  - _Requirements: 1.1_

- [x] 6.2 Implement component initialization sequence
  - Initialize Data Persistence Layer
  - Initialize Task Manager (load tasks)
  - Initialize Timing Engine (start timer)
  - Initialize Overlay Manager
  - Add error handling for each step
  - _Requirements: 1.3_

- [x] 6.3 Write unit tests for Startup Manager
  - Test Registry registration with mock
  - Test initialization sequence
  - Test error handling for Registry access denied
  - _Requirements: 1.1, 1.2, 1.3_

### 7. Application Entry Point and Integration

- [x] 7.1 Create Program.cs with Main entry point
  - Configure Serilog logging
  - Build DI container
  - Resolve and run StartupManager
  - Handle unhandled exceptions
  - _Requirements: 1.2, 1.3_

- [x] 7.2 Create system tray icon and context menu
  - Add NotifyIcon component
  - Create context menu with: Show Tasks, Settings, Exit
  - Handle Exit command gracefully
  - _Requirements: 7.2_

- [x] 7.3 Implement configuration management
  - Load configuration from SQLite on startup
  - Expose IntervalSeconds setting
  - Persist configuration changes
  - _Requirements: 2.2_

### 8. Testing and Validation

- [x] 8.1 Write integration tests
  - Test full initialization sequence
  - Test timing engine with actual timer
  - Test database operations with real SQLite file
  - _Requirements: 6.3_

- [x] 8.2 Write performance tests
  - Verify CPU utilization < 1% during idle
  - Verify timing jitter < 100ms over 1-hour period
  - Verify database operations complete < 50ms
  - _Requirements: 2.4_

- [x] 8.3 Perform manual testing checklist
  - Application starts on Windows login
  - Overlay appears over running games
  - Alt+F4, Escape, and click-outside don't dismiss overlay
  - Tasks persist after application restart
  - Progress records are time-stamped correctly
  - Application runs without admin privileges
  - Functions correctly with Windows Focus Assist enabled
  - _Requirements: 3.2, 3.3, 4.4, 5.2, 7.2, 7.3_

### 9. Installer and Distribution

- [x] 9.1 Create application installer
  - Configure assembly information and version
  - Create MSI or use MSIX packaging
  - Include .NET runtime in installer or require installation
  - _Requirements: 1.1_

- [x] 9.2 Configure installer for auto-start registration
  - Add Registry entry during installation
  - Create uninstaller that removes Registry entry
  - _Requirements: 1.1_

- [x] 9.3 Create release build configuration
  - Enable trimming for smaller binary size
  - Configure single-file publish
  - Test installed application on clean Windows 10/11 machine
  - _Requirements: 7.1_

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1.1", "1.2", "1.3"] },
    { "id": 1, "tasks": ["2.1", "2.2"] },
    { "id": 2, "tasks": ["2.3", "3.1"] },
    { "id": 3, "tasks": ["3.2", "3.3", "4.1"] },
    { "id": 4, "tasks": ["3.4", "4.2", "4.3", "5.1"] },
    { "id": 5, "tasks": ["4.4", "5.2", "5.3", "5.4"] },
    { "id": 6, "tasks": ["5.5", "6.1", "6.2"] },
    { "id": 7, "tasks": ["6.3", "7.1", "7.2", "7.3"] },
    { "id": 8, "tasks": ["8.1", "8.2", "8.3"] },
    { "id": 9, "tasks": ["9.1", "9.2", "9.3"] }
  ]
}
```

## Notes

- **Wave 0**: Project infrastructure can be done in parallel
- **Waves 1-2**: Data layer is foundational, must complete first
- **Waves 2-5**: Core modules can be developed in parallel once data layer is ready
- **Waves 5-6**: Overlay and Startup modules depend on core modules
- **Wave 7**: Integration pulls everything together
- **Waves 8-9**: Testing and packaging are final stages

**Estimated Timeline**: 3-4 weeks for complete implementation with testing
