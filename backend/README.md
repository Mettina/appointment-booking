# BookingApp

The backend is a C# ASP.NET Core Web API for managing appointment bookings.
It exposes endpoints for account access, service discovery, provider
availability, appointments, notifications, reviews, and administrative tasks.

## Main responsibilities

- Authenticate users with JWTs and apply role-based access for customers,
  providers, and administrators.
- Let providers manage services, categories, weekly working hours, and blocked
  periods.
- Let customers browse services, check availability, and request, cancel, or
  reschedule appointments.
- Let providers manage appointment requests and mark appointments complete.
- Track appointment status changes, send notifications, and accept reviews for
  completed appointments.
- Provide an assistant that searches services and available slots without
  booking on a customer's behalf.

## Structure and data

The API uses ASP.NET Core Minimal APIs. Domain, Application, and Infrastructure
projects are in place for the category and service catalog; several other
features still use the API project's existing feature structure.

Data is stored in memory. PostgreSQL is not used, and stored data is cleared
when the backend process restarts.
