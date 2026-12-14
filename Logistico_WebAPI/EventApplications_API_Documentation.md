# Event Applications API Documentation

## Description
These endpoints manage user applications to events, allowing users to apply and cancel and administrators to manage application status.

Spanish strings in the JSON examples are preserved literal API messages and sample values, not untranslated explanatory text.

## Available Endpoints

### 1. Apply to an Event
**POST** `/api/EventApplications/apply`
- **Authentication required**: Yes
- **Allowed roles**: All authenticated users

**Request Body:**
```json
{
  "eventId": 1,
  "comments": "Estoy muy interesado en participar en este evento"
}
```

**Response (200):**
```json
{
  "success": true,
  "message": "Aplicación enviada exitosamente. Estado: Pendiente.",
  "application": {
    "id": 1,
    "eventId": 1,
    "userId": "user-guid-123",
    "status": "Pending",
    "userComments": "Estoy muy interesado en participar en este evento",
    "registrationDate": "2025-07-11T10:30:00Z",
    "eventName": "Evento de Logística",
    "userName": "Juan Pérez"
  }
}
```

### 2. Cancel an Application
**PUT** `/api/EventApplications/cancel/{eventId}`
- **Authentication required**: Yes
- **Allowed roles**: All authenticated users (they can only cancel their own applications)

**Response (200):**
```json
{
  "success": true,
  "message": "Aplicación cancelada exitosamente.",
  "application": {
    "id": 1,
    "eventId": 1,
    "userId": "user-guid-123",
    "status": "CancelledByUser",
    "lastUpdated": "2025-07-11T11:00:00Z",
    "eventName": "Evento de Logística"
  }
}
```

### 3. View My Applications
**GET** `/api/EventApplications/my-applications`
- **Authentication required**: Yes
- **Allowed roles**: All authenticated users

**Response (200):**
```json
[
  {
    "id": 1,
    "eventId": 1,
    "status": "Pending",
    "userComments": "Muy interesado",
    "adminComments": null,
    "registrationDate": "2025-07-11T10:30:00Z",
    "lastUpdated": "2025-07-11T10:30:00Z",
    "event": {
      "id": 1,
      "name": "Evento de Logística",
      "description": "Descripción del evento",
      "place": "Centro de Convenciones",
      "startDate": "2025-08-15T09:00:00Z",
      "endDate": "2025-08-15T17:00:00Z",
      "payment": 50000.00,
      "photo": "evento.jpg"
    }
  }
]
```

### 4. Check Whether I Applied to an Event
**GET** `/api/EventApplications/check-application/{eventId}`
- **Authentication required**: Yes
- **Allowed roles**: All authenticated users

**Response (200):**
```json
{
  "eventId": 1,
  "userId": "user-guid-123",
  "hasApplied": true
}
```

### 5. View Applications for an Event (Admin Only)
**GET** `/api/EventApplications/event/{eventId}/applications`
- **Authentication required**: Yes
- **Allowed roles**: Admin

**Response (200):**
```json
[
  {
    "id": 1,
    "eventId": 1,
    "userId": "user-guid-123",
    "status": "Pending",
    "userComments": "Muy interesado",
    "adminComments": null,
    "registrationDate": "2025-07-11T10:30:00Z",
    "lastUpdated": "2025-07-11T10:30:00Z",
    "user": {
      "id": "user-guid-123",
      "fullName": "Juan Pérez",
      "email": "juan@example.com",
      "phoneNumber": "123456789",
      "document": "12345678",
      "age": "30",
      "experience": "5 años en logística",
      "skills": "Manejo de inventarios, coordinación"
    },
    "event": {
      "id": 1,
      "name": "Evento de Logística",
      "startDate": "2025-08-15T09:00:00Z",
      "endDate": "2025-08-15T17:00:00Z"
    }
  }
]
```

### 6. Update Application Status (Admin Only)
**PUT** `/api/EventApplications/update-status`
- **Authentication required**: Yes
- **Allowed roles**: Admin

**Request Body:**
```json
{
  "applicationId": 1,
  "newStatus": "Accepted",
  "adminComments": "Perfil ideal para el evento"
}
```

**Response (200):**
```json
{
  "success": true,
  "message": "Estado de aplicación actualizado a: Aceptado",
  "application": {
    "id": 1,
    "eventId": 1,
    "userId": "user-guid-123",
    "status": "Accepted",
    "userComments": "Muy interesado",
    "adminComments": "Perfil ideal para el evento",
    "lastUpdated": "2025-07-11T12:00:00Z",
    "userName": "Juan Pérez",
    "eventName": "Evento de Logística"
  }
}
```

### 7. View Application Details
**GET** `/api/EventApplications/{applicationId}`
- **Authentication required**: Yes
- **Allowed roles**: Application owner or Admin

**Response (200):**
```json
{
  "id": 1,
  "eventId": 1,
  "userId": "user-guid-123",
  "status": "Accepted",
  "userComments": "Muy interesado",
  "adminComments": "Perfil ideal para el evento",
  "registrationDate": "2025-07-11T10:30:00Z",
  "lastUpdated": "2025-07-11T12:00:00Z",
  "user": {
    "id": "user-guid-123",
    "fullName": "Juan Pérez",
    "email": "juan@example.com",
    "document": "12345678"
  },
  "event": {
    "id": 1,
    "name": "Evento de Logística",
    "description": "Descripción del evento",
    "place": "Centro de Convenciones",
    "startDate": "2025-08-15T09:00:00Z",
    "endDate": "2025-08-15T17:00:00Z",
    "payment": 50000.00
  }
}
```

## Application Statuses

- **Pending**: Initial status when a user applies to an event
- **Accepted**: The administrator has accepted the application
- **Rejected**: The administrator has rejected the application
- **CancelledByUser**: The user has cancelled their own application

## Business Rules

1. **A user can only apply once per event**
2. **Users cannot apply to events that have already started**
3. **Users can only cancel their own applications**
4. **Only administrators can change statuses to Accepted/Rejected**
5. **Administrators cannot mark an application as "CancelledByUser"**
6. **The status of an application already cancelled by the user cannot be changed**

## Common Error Codes

- **400**: Invalid data or business rule violation
- **401**: Unauthenticated user
- **403**: User not authorized for the action
- **404**: Application or event not found

## Complete Workflow Example

1. **User applies to an event**: POST `/api/EventApplications/apply`
2. **Admin reviews applications**: GET `/api/EventApplications/event/1/applications`
3. **Admin accepts an application**: PUT `/api/EventApplications/update-status`
4. **User checks the status**: GET `/api/EventApplications/my-applications`
